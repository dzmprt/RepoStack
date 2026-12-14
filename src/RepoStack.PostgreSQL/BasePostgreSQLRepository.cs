using System.Linq.Expressions;
using Npgsql;

namespace RepoStack.PostgreSQL;

/// <summary>
/// Npgsql-based implementation of the RepoStack repository contract.
/// </summary>
public class BasePostgreSQLRepository<TEntity> : BasePostgreSQLProvider<TEntity>, IRepository<TEntity> where TEntity : class
{
    private readonly PostgreSqlOptions options;
    private readonly ITransactionManager transactionManager;

    public BasePostgreSQLRepository(
        PostgreSqlOptions options,
        PostgreSqlSession session,
        ITransactionManager transactionManager)
        : base(options, session)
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
                    entities.Select(BuildInsert), false, cancellationToken);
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
                entities.Select(BuildUpdate), false, cancellationToken);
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

    private PostgreSqlCommand BuildInsert(TEntity entity)
    {
        var generatedKeys = Metadata.KeyProperties.Where(key => key.IsGenerated).ToArray();
        var properties = Metadata.Properties
            .Where(property => !property.IsGenerated)
            .ToArray();
        var parameters = properties
            .Select((property, index) => ($"i{index}", property.Property.GetValue(entity)))
            .ToArray();
        var returning = generatedKeys.Length == 0
            ? string.Empty
            : $" RETURNING {string.Join(", ", generatedKeys.Select(key => key.QuotedColumnName))}";
        return CreateInsertCommand(properties, parameters, returning);
    }

    private async ValueTask AddAsyncCore(TEntity entity, CancellationToken cancellationToken)
    {
        var generatedKeys = Metadata.KeyProperties.Where(key => key.IsGenerated).ToArray();
        var command = BuildInsert(entity);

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
                    PostgreSqlProjection<TEntity, object>.ConvertValue(
                        reader.GetValue(index),
                        generatedKeys[index].Property.PropertyType));
            }
        }
    }

    private PostgreSqlCommand? BuildUpdate(TEntity entity)
    {
        var setProperties = Metadata.Properties
            .Where(property => !property.IsKey && !property.IsGenerated)
            .ToArray();
        if (setProperties.Length == 0)
        {
            return null;
        }

        var assignments = setProperties
            .Select((property, index) => new
            {
                property.QuotedColumnName,
                Parameter = (Name: $"s{index}", Value: property.Property.GetValue(entity))
            })
            .ToArray();
        var keys = Metadata.KeyProperties
            .Select((property, index) => new
            {
                property.QuotedColumnName,
                Parameter = (Name: $"k{index}", Value: property.Property.GetValue(entity))
            })
            .ToArray();
        var parameters = assignments.Select(item => item.Parameter)
            .Concat(keys.Select(item => item.Parameter))
            .ToArray();
        return new PostgreSqlCommand(
            $"UPDATE {Metadata.QuotedTableName} SET " +
            string.Join(", ", assignments.Select(item =>
                $"{item.QuotedColumnName} = @{item.Parameter.Name}")) +
            " WHERE " +
            string.Join(" AND ", keys.Select(item =>
                $"{item.QuotedColumnName} = @{item.Parameter.Name}")) +
            " AND (" +
            string.Join(" OR ", assignments.Select(item =>
                $"{item.QuotedColumnName} IS DISTINCT FROM @{item.Parameter.Name}")) +
            ")",
            parameters);

    }

    private async ValueTask<int> UpsertCoreAsync(
        TEntity entity,
        CancellationToken cancellationToken)
    {
        var command = QueryBuilder.BuildUpsert(entity);
        var generatedKeys = Metadata.KeyProperties.Where(key => key.IsGenerated).ToArray();

        await using var sqlCommand = await Session.CreateCommandAsync(command, cancellationToken);
        if (generatedKeys.Length == 0)
        {
            return await sqlCommand.ExecuteNonQueryAsync(cancellationToken);
        }

        await using var reader = await sqlCommand.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken))
        {
            return 0;
        }

        for (var index = 0; index < generatedKeys.Length; index++)
        {
            var value = reader.GetValue(index);
            if (value is null or DBNull)
            {
                return 0;
            }

            generatedKeys[index].Property.SetValue(
                entity,
                PostgreSqlProjection<TEntity, object>.ConvertValue(
                    value,
                    generatedKeys[index].Property.PropertyType));
        }

        return 1;
    }

    private PostgreSqlCommand CreateInsertCommand(
        IReadOnlyList<PostgreSqlProperty> properties,
        IReadOnlyList<(string Name, object? Value)> parameters,
        string returning)
    {
        var values = properties.Count == 0
            ? "DEFAULT VALUES"
            : $"({string.Join(", ", properties.Select(property => property.QuotedColumnName))}) " +
              $"VALUES ({string.Join(", ", parameters.Select(parameter => $"@{parameter.Name}"))})";
        return new PostgreSqlCommand(
            $"INSERT INTO {Metadata.QuotedTableName} {values}{returning}",
            parameters);
    }
}
