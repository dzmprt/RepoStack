using System.Linq.Expressions;

namespace RepoStack.SqlServer;

/// <summary>
/// Microsoft.Data.SqlClient-based implementation of the RepoStack repository contract.
/// </summary>
public class BaseSqlServerRepository<TEntity> :
    BaseSqlServerProvider<TEntity>,
    IRepository<TEntity> where TEntity : class
{
    private readonly SqlServerOptions options;
    private readonly ITransactionManager transactionManager;

    public BaseSqlServerRepository(
        SqlServerOptions options,
        SqlServerSession session,
        ITransactionManager transactionManager)
        : base(options, session)
    {
        this.options = options;
        this.transactionManager = transactionManager;
    }

    public virtual async ValueTask AddAsync(
        TEntity entity,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entity);
        await ExecuteMutationAsync(async mutation =>
        {
            mutation.BeginWrite();
            await AddAsyncCore(entity, cancellationToken);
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
            mutation.BeginWrite();
            if (!Metadata.KeyProperties.Any(key => key.IsGenerated))
            {
                return await Session.ExecuteBatchAsync<TEntity>(
                    entities.Select(QueryBuilder.BuildInsert), false, cancellationToken);
            }

            foreach (var entity in entities)
            {
                await AddAsyncCore(entity, cancellationToken);
            }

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
            var custom = IsCustomQuery(specification);
            var predicate = custom ? null : specification.Predicate;
            var entity = custom
                ? await SingleAsync(specification, cancellationToken)
                : (await ReadEntitiesAsync(QueryBuilder.BuildDeleteSelection(predicate), cancellationToken)).Single();
            mutation.BeginWrite();
            var deleted = await DeleteEntityAsync(entity, cancellationToken, predicate);
            return deleted == 1 ? 1 : throw MutationTransaction.MissingEntity<TEntity>();
        }, cancellationToken);
    }

    private async ValueTask<int> DeleteEntityAsync(
        TEntity entity,
        CancellationToken cancellationToken,
        Expression<Func<TEntity, bool>>? predicate = null)
    {
        await using var sqlCommand = await Session.CreateCommandAsync(
            QueryBuilder.BuildDeleteEntity(entity, predicate), cancellationToken);
        return await sqlCommand.ExecuteNonQueryAsync(cancellationToken);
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
            if (IsCustomQuery(specification))
            {
                var affected = 0;
                foreach (var entity in await ToArrayAsync(specification, cancellationToken))
                {
                    mutation.BeginWrite();
                    affected += await DeleteEntityAsync(entity, cancellationToken);
                }

                return affected;
            }

            await using var command = await Session.CreateCommandAsync(
                QueryBuilder.BuildDelete(specification),
                cancellationToken);
            mutation.BeginWrite();
            return await command.ExecuteNonQueryAsync(cancellationToken);
        }, cancellationToken);
    }

    public virtual async ValueTask<int> UpdateAsync(
        TEntity entity,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entity);
        return await UpdateEntitiesAsync([entity], cancellationToken);
    }

    public virtual async ValueTask<int> UpdateManyAsync(
        TEntity[] entities,
        CancellationToken cancellationToken)
    {
        MutationTransaction.ValidateBatch(entities, nameof(entities), "UpdateManyAsync");
        RelationalMapping<TEntity>.ValidateKeys(entities, upsert: false);
        return await UpdateEntitiesAsync(entities, cancellationToken);
    }

    private ValueTask<int> UpdateEntitiesAsync(TEntity[] entities, CancellationToken cancellationToken) =>
        ExecuteMutationAsync(async mutation =>
        {
            await Session.ExecuteBatchAsync<TEntity>(
                entities.Select(QueryBuilder.BuildUpdateLock), true, cancellationToken);
            mutation.BeginWrite();
            return await Session.ExecuteBatchAsync<TEntity>(
                entities.Select(QueryBuilder.BuildUpdate), false, cancellationToken);
        }, cancellationToken);

    public virtual async ValueTask<int> UpsertAsync(
        TEntity entity,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entity);
        return await ExecuteMutationAsync(mutation =>
        {
            mutation.BeginWrite();
            return UpsertCoreAsync(entity, cancellationToken);
        }, cancellationToken, requireTransaction: false);
    }

    public virtual async ValueTask<int> UpsertManyAsync(
        TEntity[] entities,
        CancellationToken cancellationToken)
    {
        MutationTransaction.ValidateBatch(entities, nameof(entities), "UpsertManyAsync");
        RelationalMapping<TEntity>.ValidateKeys(entities, upsert: true);
        return await ExecuteMutationAsync(async mutation =>
        {
            mutation.BeginWrite();
            if (!Metadata.KeyProperties.Any(key => key.IsGenerated))
            {
                return await Session.ExecuteBatchAsync<TEntity>(
                    entities.Select(QueryBuilder.BuildUpsert), false, cancellationToken);
            }

            var affected = 0;
            foreach (var entity in entities)
            {
                affected += await UpsertCoreAsync(entity, cancellationToken);
            }

            return affected;
        }, cancellationToken);
    }

    private ValueTask<int> ExecuteMutationAsync(
        Func<MutationTransaction, ValueTask<int>> operation,
        CancellationToken cancellationToken,
        bool requireTransaction = true) =>
        MutationTransaction.ExecuteAsync(transactionManager, options.StartTransactionsBeforeAnyModification,
            requireTransaction, operation, cancellationToken);

    private async ValueTask AddAsyncCore(
        TEntity entity,
        CancellationToken cancellationToken)
    {
        var generatedKeys = Metadata.KeyProperties.Where(key => key.IsGenerated).ToArray();
        var command = QueryBuilder.BuildInsert(entity);

        await using var sqlCommand = await Session.CreateCommandAsync(command, cancellationToken);
        if (generatedKeys.Length == 0)
        {
            await sqlCommand.ExecuteNonQueryAsync(cancellationToken);
            return;
        }

        await using var reader = await sqlCommand.ExecuteReaderAsync(cancellationToken);
        if (await reader.ReadAsync(cancellationToken))
        {
            for (var index = 0; index < generatedKeys.Length; index++)
            {
                generatedKeys[index].Property.SetValue(
                    entity,
                    SqlServerProjection<TEntity, object>.ConvertValue(
                        reader.GetValue(index),
                        generatedKeys[index].Property.PropertyType));
            }
        }
    }

    private async ValueTask<int> UpsertCoreAsync(
        TEntity entity,
        CancellationToken cancellationToken)
    {
        await using var command = await Session.CreateCommandAsync(
            QueryBuilder.BuildUpsert(entity),
            cancellationToken);
        var generatedKeys = Metadata.KeyProperties.Where(key => key.IsGenerated).ToArray();
        if (generatedKeys.Length == 0)
        {
            return await command.ExecuteNonQueryAsync(cancellationToken);
        }

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken))
        {
            return 0;
        }

        for (var index = 0; index < generatedKeys.Length; index++)
        {
            generatedKeys[index].Property.SetValue(
                entity,
                SqlServerProjection<TEntity, object>.ConvertValue(
                    reader.GetValue(index),
                    generatedKeys[index].Property.PropertyType));
        }

        return 1;
    }
}
