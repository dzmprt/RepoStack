using System.Linq.Expressions;
using MongoDB.Bson;
using MongoDB.Driver;

namespace RepoStack.MongoDB;

/// <summary>
/// MongoDB implementation of the RepoStack repository contract.
/// </summary>
public class BaseMongoDBRepository<TEntity> : BaseMongoDBProvider<TEntity>, IRepository<TEntity>
    where TEntity : class
{
    private readonly MongoDBOptions options;
    private readonly MongoDBTransactionManager transactionManager;

    public BaseMongoDBRepository(
        IMongoDatabase database,
        MongoDBOptions options,
        MongoDBTransactionManager transactionManager)
        : base(database, options, transactionManager)
    {
        this.options = options;
        this.transactionManager = transactionManager;
    }

    public virtual async ValueTask AddAsync(TEntity entity, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entity);
        await ExecuteMutationAsync(async mutation =>
        {
            mutation.BeginWrite();
            if (transactionManager.Session is { } session)
            {
                await Collection.InsertOneAsync(session, entity, cancellationToken: cancellationToken);
            }
            else
            {
                await Collection.InsertOneAsync(entity, cancellationToken: cancellationToken);
            }

            return 1;
        }, cancellationToken, requireTransaction: false);
    }

    public virtual async ValueTask AddManyAsync(
        TEntity[] entities,
        CancellationToken cancellationToken)
    {
        MutationTransaction.ValidateBatch(entities, nameof(entities), "AddManyAsync");
        await ExecuteMutationAsync(async mutation =>
        {
            var session = transactionManager.Session!;
            mutation.BeginWrite();
            await Collection.InsertManyAsync(session, entities, cancellationToken: cancellationToken);
            return entities.Length;
        }, cancellationToken);
    }

    public virtual ValueTask<int> DeleteAsync(
        Expression<Func<TEntity, bool>>? predicate,
        CancellationToken cancellationToken) =>
        DeleteAsync(new Query<TEntity>(predicate), cancellationToken);

    public virtual async ValueTask<int> DeleteAsync(
        IQuery<TEntity> specification,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(specification);
        return await ExecuteMutationAsync(async mutation =>
        {
            var entity = await SingleAsync(specification, cancellationToken);
            var filter = CreateDeleteFilter(specification, entity);
            mutation.BeginWrite();
            var result = transactionManager.Session is { } session
                ? await Collection.DeleteOneAsync(session, filter, cancellationToken: cancellationToken)
                : await Collection.DeleteOneAsync(filter, cancellationToken: cancellationToken);
            return result.DeletedCount == 1 ? 1 : throw MutationTransaction.MissingEntity<TEntity>();
        }, cancellationToken, requireTransaction: false);
    }

    public virtual ValueTask<int> DeleteManyAsync(
        Expression<Func<TEntity, bool>>? predicate,
        CancellationToken cancellationToken) =>
        DeleteManyAsync(new Query<TEntity>(predicate), cancellationToken);

    public virtual async ValueTask<int> DeleteManyAsync(
        IQuery<TEntity> specification,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(specification);
        return await ExecuteMutationAsync(async mutation =>
        {
            var session = transactionManager.Session!;
            var filter = await CreateDeleteFilterAsync(specification, cancellationToken);
            mutation.BeginWrite();
            var result = await Collection.DeleteManyAsync(session, filter, cancellationToken: cancellationToken);
            return checked((int)result.DeletedCount);
        }, cancellationToken);
    }

    public virtual async ValueTask<int> UpdateAsync(
        TEntity entity,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entity);
        return await ReplaceAsync(entity, upsert: false, cancellationToken);
    }

    public virtual async ValueTask<int> UpdateManyAsync(
        TEntity[] entities,
        CancellationToken cancellationToken)
    {
        MutationTransaction.ValidateBatch(entities, nameof(entities), "UpdateManyAsync");
        return await ExecuteMutationAsync(async mutation =>
        {
            var session = transactionManager.Session!;
            var ids = entities.Select(GetId).ToArray();
            MutationTransaction.RequireUniqueKeys(ids.Select(id => new object?[] { id }));
            var matches = await Collection.CountDocumentsAsync(session,
                Builders<TEntity>.Filter.In("_id", ids), cancellationToken: cancellationToken);
            if (matches != ids.Length)
            {
                throw MutationTransaction.MissingEntity<TEntity>();
            }

            var filters = ids.Select(id => Builders<TEntity>.Filter.Eq("_id", id)).ToArray();
            var writes = entities.Select((entity, index) => new ReplaceOneModel<TEntity>(filters[index], entity));
            mutation.BeginWrite();
            var result = await Collection.BulkWriteAsync(session, writes, cancellationToken: cancellationToken);
            if (result.MatchedCount != entities.Length)
            {
                throw MutationTransaction.MissingEntity<TEntity>();
            }

            return checked((int)result.ModifiedCount);
        }, cancellationToken);
    }

    public virtual async ValueTask<int> UpsertAsync(
        TEntity entity,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entity);
        return await ReplaceAsync(entity, upsert: true, cancellationToken);
    }

    private ValueTask<int> ReplaceAsync(TEntity entity, bool upsert, CancellationToken cancellationToken) =>
        ExecuteMutationAsync(async mutation =>
        {
            var filter = CreateIdFilter(entity);
            var session = transactionManager.Session;
            if (!upsert && session is { IsInTransaction: true } &&
                !await Collection.Find(session, filter).Limit(1).AnyAsync(cancellationToken))
            {
                throw MutationTransaction.MissingEntity<TEntity>();
            }

            var replaceOptions = new ReplaceOptions { IsUpsert = upsert };
            mutation.BeginWrite();
            var result = session is null
                ? await Collection.ReplaceOneAsync(filter, entity, replaceOptions, cancellationToken)
                : await Collection.ReplaceOneAsync(session, filter, entity, replaceOptions, cancellationToken);
            if (!upsert && result.MatchedCount == 0)
            {
                throw MutationTransaction.MissingEntity<TEntity>();
            }

            return checked((int)(result.ModifiedCount + (result.UpsertedId is null ? 0 : 1)));
        }, cancellationToken, requireTransaction: false);

    public virtual async ValueTask<int> UpsertManyAsync(
        TEntity[] entities,
        CancellationToken cancellationToken)
    {
        MutationTransaction.ValidateBatch(entities, nameof(entities), "UpsertManyAsync");
        return await ExecuteMutationAsync(async mutation =>
        {
            var session = transactionManager.Session!;
            MutationTransaction.RequireUniqueKeys(entities.Select(entity => new object?[] { GetId(entity) }));
            var writes = entities
                .Select(entity => (WriteModel<TEntity>)new ReplaceOneModel<TEntity>(
                    CreateIdFilter(entity),
                    entity)
                {
                    IsUpsert = true
                })
                .ToArray();
            mutation.BeginWrite();
            var result = await Collection.BulkWriteAsync(session, writes, cancellationToken: cancellationToken);
            return checked((int)(result.ModifiedCount + result.Upserts.Count));
        }, cancellationToken);
    }

    private ValueTask<int> ExecuteMutationAsync(
        Func<MutationTransaction, ValueTask<int>> operation,
        CancellationToken cancellationToken,
        bool requireTransaction = true) =>
        MutationTransaction.ExecuteAsync(transactionManager, options.StartTransactionsBeforeAnyModification,
            requireTransaction, operation, cancellationToken);

    private static FilterDefinition<TEntity> CreateIdFilter(TEntity entity)
    {
        return Builders<TEntity>.Filter.Eq("_id", GetId(entity));
    }


    private async ValueTask<FilterDefinition<TEntity>> CreateDeleteFilterAsync(
        IQuery<TEntity> query,
        CancellationToken cancellationToken)
    {
        if (query.GetType() != typeof(Query<TEntity>))
        {
            var customIds = (await ToArrayAsync(query, cancellationToken))
                .Select(GetId)
                .ToArray();
            return Builders<TEntity>.Filter.In("_id", customIds);
        }

        if (query.Orderings.Count == 0 && !query.Limit.HasValue && !query.Offset.HasValue)
        {
            return query.Predicate is null
                ? Builders<TEntity>.Filter.Empty
                : Builders<TEntity>.Filter.Where(MongoQuerySemantics.Normalize(query.Predicate));
        }

        var ids = (await ToArrayAsync(query, cancellationToken))
            .Select(entity => GetId(entity))
            .ToArray();
        var idsFilter = Builders<TEntity>.Filter.In("_id", ids);
        return query.Predicate is null
            ? idsFilter
            : Builders<TEntity>.Filter.And(
                idsFilter,
                Builders<TEntity>.Filter.Where(MongoQuerySemantics.Normalize(query.Predicate)));
    }

    private static FilterDefinition<TEntity> CreateDeleteFilter(
        IQuery<TEntity> query,
        TEntity entity)
    {
        var idFilter = CreateIdFilter(entity);
        var predicate = query.GetType() == typeof(Query<TEntity>) ? query.Predicate : null;
        return predicate is null
            ? idFilter
            : Builders<TEntity>.Filter.And(
                idFilter,
                Builders<TEntity>.Filter.Where(MongoQuerySemantics.Normalize(predicate)));
    }

    private static BsonValue GetId(TEntity entity)
    {
        var document = entity.ToBsonDocument();
        if (!document.TryGetValue("_id", out var id))
        {
            throw new InvalidOperationException(
                $"Entity '{typeof(TEntity).Name}' must define a BSON id for update and delete operations.");
        }

        return id;
    }
}
