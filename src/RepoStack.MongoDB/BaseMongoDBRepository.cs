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
        await BeginTransactionIfConfiguredAsync(cancellationToken);

        if (transactionManager.Session is { } session)
        {
            await Collection.InsertOneAsync(session, entity, cancellationToken: cancellationToken);
            return;
        }

        await Collection.InsertOneAsync(entity, cancellationToken: cancellationToken);
    }

    public virtual async ValueTask AddManyAsync(
        TEntity[] entities,
        CancellationToken cancellationToken)
    {
        ValidateBatch(entities, nameof(entities), "AddManyAsync");

        var session = await RequireBatchTransactionAsync(nameof(AddManyAsync), cancellationToken);
        await Collection.InsertManyAsync(session, entities, cancellationToken: cancellationToken);
    }

    public virtual async ValueTask<int> DeleteAsync(
        IQuery<TEntity> specification,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(specification);
        await BeginTransactionIfConfiguredAsync(cancellationToken);
        var entity = await SingleAsync(specification, cancellationToken);
        var filter = CreateDeleteFilter(specification, entity);

        DeleteResult result;
        if (transactionManager.Session is { } session)
        {
            result = await Collection.DeleteOneAsync(
                session,
                filter,
                cancellationToken: cancellationToken);
        }
        else
        {
            result = await Collection.DeleteOneAsync(
                filter,
                cancellationToken: cancellationToken);
        }

        return checked((int)result.DeletedCount);
    }

    public virtual async ValueTask<int> DeleteManyAsync(
        IQuery<TEntity> specification,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(specification);
        var session = await RequireBatchTransactionAsync(nameof(DeleteManyAsync), cancellationToken);

        var filter = await CreateDeleteFilterAsync(specification, cancellationToken);
        var result = await Collection.DeleteManyAsync(session, filter, cancellationToken: cancellationToken);
        return checked((int)result.DeletedCount);
    }

    public virtual async ValueTask<int> UpdateAsync(
        TEntity entity,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entity);
        await BeginTransactionIfConfiguredAsync(cancellationToken);

        ReplaceOneResult result;
        if (transactionManager.Session is { } session)
        {
            result = await Collection.ReplaceOneAsync(
                session,
                CreateIdFilter(entity),
                entity,
                cancellationToken: cancellationToken);
        }
        else
        {
            result = await Collection.ReplaceOneAsync(
                CreateIdFilter(entity),
                entity,
                cancellationToken: cancellationToken);
        }

        return checked((int)result.ModifiedCount);
    }

    public virtual async ValueTask<int> UpdateManyAsync(
        TEntity[] entities,
        CancellationToken cancellationToken)
    {
        ValidateBatch(entities, nameof(entities), "UpdateManyAsync");

        var session = await RequireBatchTransactionAsync(nameof(UpdateManyAsync), cancellationToken);
        var filters = entities.Select(CreateIdFilter).ToArray();
        foreach (var filter in filters)
        {
            if (!await Collection.Find(session, filter).Limit(1).AnyAsync(cancellationToken))
            {
                throw UpdateBatch.MissingEntity<TEntity>();
            }
        }

        var writes = entities.Select((entity, index) => new ReplaceOneModel<TEntity>(filters[index], entity));
        var result = await Collection.BulkWriteAsync(session, writes, cancellationToken: cancellationToken);
        if (result.MatchedCount != entities.Length)
        {
            // MongoDB has no savepoints to undo only the replacements in this batch.
            await transactionManager.RollbackTransactionIfExistsAsync();
            throw UpdateBatch.MissingEntity<TEntity>();
        }

        return checked((int)result.ModifiedCount);
    }

    public virtual async ValueTask<int> UpsertAsync(
        TEntity entity,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entity);
        await BeginTransactionIfConfiguredAsync(cancellationToken);
        var filter = CreateIdFilter(entity);
        var options = new ReplaceOptions { IsUpsert = true };
        ReplaceOneResult result;
        if (transactionManager.Session is { } session)
        {
            result = await Collection.ReplaceOneAsync(
                session,
                filter,
                entity,
                options,
                cancellationToken);
        }
        else
        {
            result = await Collection.ReplaceOneAsync(
                filter,
                entity,
                options,
                cancellationToken);
        }

        return checked((int)(result.ModifiedCount + (result.UpsertedId is null ? 0 : 1)));
    }

    public virtual async ValueTask<int> UpsertManyAsync(
        TEntity[] entities,
        CancellationToken cancellationToken)
    {
        ValidateBatch(entities, nameof(entities), "UpsertManyAsync");

        var session = await RequireBatchTransactionAsync(nameof(UpsertManyAsync), cancellationToken);
        var writes = entities
            .Select(entity => (WriteModel<TEntity>)new ReplaceOneModel<TEntity>(
                CreateIdFilter(entity),
                entity)
            {
                IsUpsert = true
            })
            .ToArray();
        var result = await Collection.BulkWriteAsync(session, writes, cancellationToken: cancellationToken);
        return checked((int)(result.ModifiedCount + result.Upserts.Count));
    }

    private async ValueTask<IClientSessionHandle> RequireBatchTransactionAsync(
        string operation, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await BeginTransactionIfConfiguredAsync(cancellationToken);
        return transactionManager.Session is { IsInTransaction: true } session
            ? session
            : throw new NotSupportedException(
                $"MongoDB {operation} requires an active transaction. " +
                "Begin a transaction explicitly or enable StartTransactionsBeforeAnyModification.");
    }

    private async ValueTask BeginTransactionIfConfiguredAsync(CancellationToken cancellationToken)
    {
        if (options.StartTransactionsBeforeAnyModification)
        {
            await transactionManager.BeginTransactionIfNotExistsAsync(cancellationToken);
        }
    }

    private static FilterDefinition<TEntity> CreateIdFilter(TEntity entity)
    {
        return Builders<TEntity>.Filter.Eq("_id", GetId(entity));
    }

    private static void ValidateBatch(
        TEntity[] entities,
        string parameterName,
        string methodName)
    {
        ArgumentNullException.ThrowIfNull(entities, parameterName);
        if (entities.Length == 0)
        {
            throw new ArgumentException(
                $"{methodName} requires at least one entity.",
                parameterName);
        }

        if (entities.Any(entity => entity is null))
        {
            throw new ArgumentException(
                $"{methodName} cannot contain null elements.",
                parameterName);
        }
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
