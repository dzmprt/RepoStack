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
        await BeginTransactionIfConfiguredAsync(cancellationToken);
        await AddAsyncCore(entity, cancellationToken);
    }

    public virtual async ValueTask AddManyAsync(
        TEntity[] entities,
        CancellationToken cancellationToken)
    {
        ValidateBatch(entities, nameof(entities), "AddManyAsync");
        await BeginTransactionIfConfiguredAsync(cancellationToken);
        foreach (var entity in entities)
        {
            await AddAsyncCore(entity, cancellationToken);
        }
    }

    public virtual async ValueTask<int> DeleteAsync(
        IQuery<TEntity> specification,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(specification);
        var predicate = IsCustomQuery(specification) ? null : specification.Predicate;
        var entity = await SingleAsync(specification, cancellationToken);
        await BeginTransactionIfConfiguredAsync(cancellationToken);
        return await DeleteEntityAsync(entity, cancellationToken, predicate);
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

    public virtual async ValueTask<int> DeleteManyAsync(
        IQuery<TEntity> specification,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(specification);
        await BeginTransactionIfConfiguredAsync(cancellationToken);
        if (IsCustomQuery(specification))
        {
            var affected = 0;
            foreach (var entity in await ToArrayAsync(specification, cancellationToken))
            {
                affected += await DeleteEntityAsync(entity, cancellationToken);
            }

            return affected;
        }

        await using var command = await Session.CreateCommandAsync(
            QueryBuilder.BuildDelete(specification),
            cancellationToken);
        return await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public virtual async ValueTask<int> UpdateAsync(
        TEntity entity,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entity);
        await BeginTransactionIfConfiguredAsync(cancellationToken);
        return await UpdateCoreAsync(entity, cancellationToken);
    }

    public virtual async ValueTask<int> UpdateManyAsync(
        TEntity[] entities,
        CancellationToken cancellationToken)
    {
        ValidateBatch(entities, nameof(entities), "UpdateManyAsync");
        return await UpdateBatch.ExecuteAsync(transactionManager, options.StartTransactionsBeforeAnyModification, async () =>
        {
            foreach (var entity in entities)
            {
                await using var command = await Session.CreateCommandAsync(
                    QueryBuilder.BuildUpdateLock(entity), cancellationToken);
                if (await command.ExecuteScalarAsync(cancellationToken) is null)
                {
                    throw UpdateBatch.MissingEntity<TEntity>();
                }
            }

            var updatedCount = 0;
            foreach (var entity in entities)
            {
                updatedCount += await UpdateCoreAsync(entity, cancellationToken);
            }

            return updatedCount;
        }, cancellationToken);
    }

    public virtual async ValueTask<int> UpsertAsync(
        TEntity entity,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entity);
        await BeginTransactionIfConfiguredAsync(cancellationToken);
        return await UpsertCoreAsync(entity, cancellationToken);
    }

    public virtual async ValueTask<int> UpsertManyAsync(
        TEntity[] entities,
        CancellationToken cancellationToken)
    {
        ValidateBatch(entities, nameof(entities), "UpsertManyAsync");

        await BeginTransactionIfConfiguredAsync(cancellationToken);
        var affected = 0;
        foreach (var entity in entities)
        {
            affected += await UpsertCoreAsync(entity, cancellationToken);
        }

        return affected;
    }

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

    private async ValueTask<int> UpdateCoreAsync(
        TEntity entity,
        CancellationToken cancellationToken)
    {
        var command = QueryBuilder.BuildUpdate(entity);
        if (command is null)
        {
            return 0;
        }

        await using var sqlCommand = await Session.CreateCommandAsync(command, cancellationToken);
        return await sqlCommand.ExecuteNonQueryAsync(cancellationToken);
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

    private async ValueTask BeginTransactionIfConfiguredAsync(
        CancellationToken cancellationToken)
    {
        if (options.StartTransactionsBeforeAnyModification)
        {
            await transactionManager.BeginTransactionIfNotExistsAsync(cancellationToken);
        }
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
}
