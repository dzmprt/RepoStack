using System.Linq.Expressions;
using Npgsql;

namespace RepoStack.PostgreSQL;

/// <summary>
/// Npgsql-based implementation of the RepoStack read provider contract.
/// </summary>
public class BasePostgreSQLProvider<TEntity> : IProvider<TEntity> where TEntity : class
{
    private readonly PostgreSqlSession session;
    private readonly PostgreSqlMetadata<TEntity> metadata;
    private readonly PostgreSqlQueryBuilder<TEntity> queryBuilder;

    public BasePostgreSQLProvider(PostgreSqlOptions options, PostgreSqlSession session)
    {
        ArgumentNullException.ThrowIfNull(options);
        this.session = session;
        metadata = new PostgreSqlMetadata<TEntity>(options);
        queryBuilder = new PostgreSqlQueryBuilder<TEntity>(metadata);
    }

    public virtual ValueTask<TEntity[]> ToArrayAsync(
        Expression<Func<TEntity, bool>>? predicate,
        IQueryOrder<TEntity>[]? orderings,
        int? limit,
        int? offset,
        CancellationToken cancellationToken) =>
        ToArrayAsync(new Query<TEntity>(predicate, orderings, limit, offset), cancellationToken);

    public virtual async ValueTask<TEntity[]> ToArrayAsync(
        IQuery<TEntity> specQuery,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(specQuery);
        if (IsCustomQuery(specQuery))
        {
            return specQuery.ApplyQuery(
                (await ReadEntitiesAsync(queryBuilder.BuildUnfiltered(), cancellationToken))
                    .AsQueryable())
                .ToArray();
        }

        return await ReadEntitiesAsync(queryBuilder.Build(specQuery), cancellationToken);
    }

    public virtual async ValueTask<TEntity[]> DistinctAsync(
        IQuery<TEntity> specQuery,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(specQuery);
        if (IsCustomQuery(specQuery))
        {
            return specQuery.ApplyDistinct(
                (await ReadEntitiesAsync(queryBuilder.BuildUnfiltered(), cancellationToken))
                    .AsQueryable())
                .ToArray();
        }

        return await ReadEntitiesAsync(
            queryBuilder.BuildDistinct(specQuery),
            cancellationToken);
    }

    public virtual async ValueTask<TEntity[]> ToArrayAsync(
        CancellationToken cancellationToken) =>
        await ReadEntitiesAsync(queryBuilder.BuildUnfiltered(), cancellationToken);

    public virtual async ValueTask<TResult[]> ToArrayAsync<TResult>(
        IQuery<TEntity, TResult> specQuery,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(specQuery);
        if (IsCustomQuery(specQuery))
        {
            return specQuery.ApplyQuery(
                (await ReadEntitiesAsync(queryBuilder.BuildUnfiltered(), cancellationToken))
                    .AsQueryable())
                .ToArray();
        }

        var projection = PostgreSqlProjection<TEntity, TResult>.Create(specQuery.Selector, metadata);
        return await ReadProjectedAsync(projection, queryBuilder.Build(projection, specQuery), cancellationToken);
    }

    public virtual async ValueTask<TResult[]> DistinctAsync<TResult>(
        IQuery<TEntity, TResult> specQuery,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(specQuery);
        if (IsCustomQuery(specQuery))
        {
            return specQuery.ApplyDistinct(
                (await ReadEntitiesAsync(queryBuilder.BuildUnfiltered(), cancellationToken))
                    .AsQueryable())
                .ToArray();
        }

        var projection = PostgreSqlProjection<TEntity, TResult>.Create(specQuery.Selector, metadata);
        return await ReadProjectedAsync(
            projection,
            queryBuilder.BuildDistinct(projection, specQuery),
            cancellationToken);
    }

    public virtual async ValueTask<TEntity?> FirstOrDefaultAsync(
        IQuery<TEntity> specQuery,
        CancellationToken cancellationToken)
    {
        if (IsCustomQuery(specQuery))
        {
            return specQuery.ApplyWithoutPagination(
                    (await ReadEntitiesAsync(
                        queryBuilder.BuildUnfiltered(),
                        cancellationToken)).AsQueryable())
                .FirstOrDefault();
        }

        var items = await ReadEntitiesAsync(
            queryBuilder.BuildFirst(WithoutPagination(specQuery)),
            cancellationToken,
            1);
        return items.Length == 0 ? null : items[0];
    }

    public virtual async ValueTask<TEntity> FirstAsync(
        IQuery<TEntity> specQuery,
        CancellationToken cancellationToken)
    {
        if (IsCustomQuery(specQuery))
        {
            return specQuery.ApplyWithoutPagination(
                    (await ReadEntitiesAsync(
                        queryBuilder.BuildUnfiltered(),
                        cancellationToken)).AsQueryable())
                .First();
        }

        var item = await FirstOrDefaultAsync(specQuery, cancellationToken);
        return item ?? throw new InvalidOperationException("Sequence contains no elements.");
    }

    public virtual ValueTask<TEntity?> FirstOrDefaultAsync(
        Expression<Func<TEntity, bool>>? predicate,
        CancellationToken cancellationToken) =>
        FirstOrDefaultAsync(new Query<TEntity>(predicate), cancellationToken);

    public virtual ValueTask<TEntity> FirstAsync(
        Expression<Func<TEntity, bool>>? predicate,
        CancellationToken cancellationToken) =>
        FirstAsync(new Query<TEntity>(predicate), cancellationToken);

    public virtual ValueTask<TEntity?> FirstOrDefaultAsync(
        Expression<Func<TEntity, bool>>? predicate,
        IQueryOrder<TEntity>[]? orderings,
        int? limit,
        int? offset,
        CancellationToken cancellationToken) =>
        FirstOrDefaultAsync(new Query<TEntity>(predicate, orderings), cancellationToken);

    public virtual ValueTask<TEntity> FirstAsync(
        Expression<Func<TEntity, bool>>? predicate,
        IQueryOrder<TEntity>[]? orderings,
        int? limit,
        int? offset,
        CancellationToken cancellationToken) =>
        FirstAsync(new Query<TEntity>(predicate, orderings), cancellationToken);

    public virtual async ValueTask<TResult?> FirstOrDefaultAsync<TResult>(
        IQuery<TEntity, TResult> specQuery,
        CancellationToken cancellationToken)
    {
        if (IsCustomQuery(specQuery))
        {
            return specQuery.ApplyWithoutPagination(
                (await ReadEntitiesAsync(queryBuilder.BuildUnfiltered(), cancellationToken))
                    .AsQueryable())
                .FirstOrDefault();
        }

        var projection = PostgreSqlProjection<TEntity, TResult>.Create(specQuery.Selector, metadata);
        var command = queryBuilder.BuildFirst(
            projection,
            WithoutPagination(specQuery));
        await using var sqlCommand = await session.CreateCommandAsync(command, cancellationToken);
        await using var reader = await sqlCommand.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken)
            ? projection.Materialize(reader)
            : default;
    }

    public virtual async ValueTask<TResult> FirstAsync<TResult>(
        IQuery<TEntity, TResult> specQuery,
        CancellationToken cancellationToken)
    {
        if (IsCustomQuery(specQuery))
        {
            return specQuery.ApplyWithoutPagination(
                (await ReadEntitiesAsync(queryBuilder.BuildUnfiltered(), cancellationToken))
                    .AsQueryable())
                .First();
        }

        var projection = PostgreSqlProjection<TEntity, TResult>.Create(specQuery.Selector, metadata);
        var command = queryBuilder.BuildFirst(
            projection,
            WithoutPagination(specQuery));
        await using var sqlCommand = await session.CreateCommandAsync(command, cancellationToken);
        await using var reader = await sqlCommand.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken))
        {
            throw new InvalidOperationException("Sequence contains no elements.");
        }

        return projection.Materialize(reader);
    }

    public virtual async ValueTask<TEntity?> FirstOrDefaultAsync(
        CancellationToken cancellationToken)
    {
        var command = queryBuilder.BuildFirst(new Query<TEntity>());
        return (await ReadEntitiesAsync(command, cancellationToken, 1)).FirstOrDefault();
    }

    public virtual async ValueTask<TEntity> FirstAsync(CancellationToken cancellationToken)
    {
        var item = await FirstOrDefaultAsync(cancellationToken);
        return item ?? throw new InvalidOperationException("Sequence contains no elements.");
    }

    public virtual ValueTask<TEntity?> SingleOrDefaultAsync(
        IQuery<TEntity> specQuery,
        CancellationToken cancellationToken) =>
        IsCustomQuery(specQuery)
            ? SingleFromCustomAsync(specQuery, cancellationToken, required: false)
            : ReadSingleAsync(specQuery, cancellationToken, required: false);

    public virtual ValueTask<TEntity?> SingleOrDefaultAsync(
        Expression<Func<TEntity, bool>>? predicate,
        CancellationToken cancellationToken) =>
        SingleOrDefaultAsync(new Query<TEntity>(predicate), cancellationToken);

    public virtual ValueTask<TEntity?> SingleOrDefaultAsync(
        Expression<Func<TEntity, bool>>? predicate,
        IQueryOrder<TEntity>[]? orderings,
        int? limit,
        int? offset,
        CancellationToken cancellationToken) =>
        SingleOrDefaultAsync(new Query<TEntity>(predicate, orderings), cancellationToken);

    public virtual async ValueTask<TResult?> SingleOrDefaultAsync<TResult>(
        IQuery<TEntity, TResult> specQuery,
        CancellationToken cancellationToken)
    {
        if (IsCustomQuery(specQuery))
        {
            var result = specQuery.ApplyWithoutPagination(
                (await ReadEntitiesAsync(queryBuilder.BuildUnfiltered(), cancellationToken))
                    .AsQueryable());
            return result.SingleOrDefault();
        }

        return await ReadSingleProjectedAsync(specQuery, cancellationToken, required: false);
    }

    public virtual async ValueTask<TEntity?> SingleOrDefaultAsync(CancellationToken cancellationToken) =>
        await ReadSingleAsync(
            new Query<TEntity>(),
            cancellationToken,
            required: false);

    public virtual async ValueTask<TEntity> SingleAsync(
        IQuery<TEntity> specQuery,
        CancellationToken cancellationToken) =>
        IsCustomQuery(specQuery)
            ? (await SingleFromCustomAsync(specQuery, cancellationToken, required: true))!
            : (await ReadSingleAsync(specQuery, cancellationToken, required: true))!;

    public virtual ValueTask<TEntity> SingleAsync(
        Expression<Func<TEntity, bool>>? predicate,
        CancellationToken cancellationToken) =>
        SingleAsync(new Query<TEntity>(predicate), cancellationToken);

    public virtual async ValueTask<TEntity> SingleAsync(CancellationToken cancellationToken) =>
        (await ReadSingleAsync(new Query<TEntity>(), cancellationToken, required: true))!;

    public virtual async ValueTask<TResult> SingleAsync<TResult>(
        IQuery<TEntity, TResult> specQuery,
        CancellationToken cancellationToken)
    {
        if (IsCustomQuery(specQuery))
        {
            return specQuery.ApplyWithoutPagination(
                    (await ReadEntitiesAsync(queryBuilder.BuildUnfiltered(), cancellationToken))
                        .AsQueryable())
                .Single();
        }

        return (await ReadSingleProjectedAsync(specQuery, cancellationToken, required: true))!;
    }

    public virtual async ValueTask<long> CountAsync(
        IQuery<TEntity> specQuery,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(specQuery);
        return IsCustomQuery(specQuery)
            ? specQuery.ApplyWithoutPagination(
                    (await ReadEntitiesAsync(queryBuilder.BuildUnfiltered(), cancellationToken))
                        .AsQueryable())
                .LongCount()
            : await ExecuteInt64Async(
                queryBuilder.BuildCount(queryBuilder.Build(new Query<TEntity>(specQuery.Predicate))),
                cancellationToken);
    }

    public virtual ValueTask<long> CountAsync(
        Expression<Func<TEntity, bool>>? predicate,
        CancellationToken cancellationToken) =>
        CountAsync(new Query<TEntity>(predicate), cancellationToken);

    public virtual async ValueTask<long> CountAsync(CancellationToken cancellationToken) =>
        await ExecuteInt64Async(queryBuilder.BuildCount(queryBuilder.BuildUnfiltered()), cancellationToken);

    public virtual async ValueTask<long> CountAsync<TResult>(
        IQuery<TEntity, TResult> specQuery,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(specQuery);
        if (IsCustomQuery(specQuery))
        {
            return specQuery.ApplyWithoutPagination(
                (await ReadEntitiesAsync(queryBuilder.BuildUnfiltered(), cancellationToken))
                    .AsQueryable())
                .LongCount();
        }

        return await ExecuteInt64Async(
            queryBuilder.BuildCount(queryBuilder.Build(new Query<TEntity>(specQuery.Predicate))),
            cancellationToken);
    }

    public virtual async ValueTask<bool> AnyAsync(
        IQuery<TEntity> specQuery,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(specQuery);
        return IsCustomQuery(specQuery)
            ? specQuery.ApplyQuery(
                    (await ReadEntitiesAsync(queryBuilder.BuildUnfiltered(), cancellationToken))
                        .AsQueryable())
                .Any()
            : await ExecuteBoolAsync(
                queryBuilder.BuildExists(queryBuilder.Build(specQuery)),
                cancellationToken);
    }

    public virtual ValueTask<bool> AnyAsync(
        Expression<Func<TEntity, bool>>? predicate,
        CancellationToken cancellationToken) =>
        AnyAsync(new Query<TEntity>(predicate), cancellationToken);

    public virtual async ValueTask<bool> AnyAsync<TResult>(
        IQuery<TEntity, TResult> specQuery,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(specQuery);
        ArgumentNullException.ThrowIfNull(specQuery.Selector);
        if (IsCustomQuery(specQuery))
        {
            return specQuery.ApplyQuery(
                (await ReadEntitiesAsync(queryBuilder.BuildUnfiltered(), cancellationToken))
                    .AsQueryable())
                .Any();
        }

        return await AnyAsync(
            new Query<TEntity>(
                specQuery.Predicate,
                specQuery.Orderings,
                specQuery.Limit,
                specQuery.Offset),
            cancellationToken);
    }

    public virtual async ValueTask<bool> AnyAsync(CancellationToken cancellationToken) =>
        await ExecuteBoolAsync(queryBuilder.BuildExists(queryBuilder.BuildUnfiltered()), cancellationToken);

    public virtual ValueTask<long?> MinAsync(
        Expression<Func<TEntity, long>> selector,
        IQuery<TEntity> specQuery,
        CancellationToken cancellationToken) =>
        ExecuteAggregateAsync(selector, specQuery, "MIN", cancellationToken);

    public virtual ValueTask<long?> MinAsync(
        Expression<Func<TEntity, long>> selector,
        CancellationToken cancellationToken) =>
        MinAsync(selector, new Query<TEntity>(), cancellationToken);

    public virtual ValueTask<string?> MinAsync(
        Expression<Func<TEntity, string>> selector,
        IQuery<TEntity> specQuery,
        CancellationToken cancellationToken) =>
        ExecuteAggregateAsync(selector, specQuery, "MIN", cancellationToken);

    public virtual ValueTask<string?> MinAsync(
        Expression<Func<TEntity, string>> selector,
        CancellationToken cancellationToken) =>
        MinAsync(selector, new Query<TEntity>(), cancellationToken);

    public virtual ValueTask<long?> MaxAsync(
        Expression<Func<TEntity, long>> selector,
        IQuery<TEntity> specQuery,
        CancellationToken cancellationToken) =>
        ExecuteAggregateAsync(selector, specQuery, "MAX", cancellationToken);

    public virtual ValueTask<long?> MaxAsync(
        Expression<Func<TEntity, long>> selector,
        CancellationToken cancellationToken) =>
        MaxAsync(selector, new Query<TEntity>(), cancellationToken);

    public virtual ValueTask<string?> MaxAsync(
        Expression<Func<TEntity, string>> selector,
        IQuery<TEntity> specQuery,
        CancellationToken cancellationToken) =>
        ExecuteAggregateAsync(selector, specQuery, "MAX", cancellationToken);

    public virtual ValueTask<string?> MaxAsync(
        Expression<Func<TEntity, string>> selector,
        CancellationToken cancellationToken) =>
        MaxAsync(selector, new Query<TEntity>(), cancellationToken);

    internal PostgreSqlMetadata<TEntity> Metadata => metadata;

    internal PostgreSqlQueryBuilder<TEntity> QueryBuilder => queryBuilder;

    internal PostgreSqlSession Session => session;

    internal static bool IsCustomQuery(IQuery<TEntity> query) =>
        !QueryExecutionExtensions.UsesDefaultApplication<IQuery<TEntity>, Query<TEntity>>(query);

    internal static bool IsCustomQuery<TResult>(IQuery<TEntity, TResult> query) =>
        !QueryExecutionExtensions.UsesDefaultApplication<IQuery<TEntity, TResult>, Query<TEntity, TResult>>(query);

    private async ValueTask<TEntity?> SingleFromCustomAsync(
        IQuery<TEntity> query,
        CancellationToken cancellationToken,
        bool required)
    {
        var result = query.ApplyWithoutPagination(
            (await ReadEntitiesAsync(queryBuilder.BuildUnfiltered(), cancellationToken))
                .AsQueryable());
        return required ? result.Single() : result.SingleOrDefault();
    }

    private async ValueTask<TEntity[]> ReadSingleEntitiesAsync(
        IQuery<TEntity> query,
        CancellationToken cancellationToken)
    {
        var command = queryBuilder.LimitForSingle(
            queryBuilder.Build(WithoutPagination(query)));
        return await ReadEntitiesAsync(command, cancellationToken, 2);
    }

    private async ValueTask<TEntity?> ReadSingleAsync(
        IQuery<TEntity> query,
        CancellationToken cancellationToken,
        bool required)
    {
        var result = await ReadSingleEntitiesAsync(query, cancellationToken);
        EnsureSingleResult(result.Length, required);
        return result.Length == 0 ? null : result[0];
    }

    private async ValueTask<TResult?> ReadSingleProjectedAsync<TResult>(
        IQuery<TEntity, TResult> specQuery,
        CancellationToken cancellationToken,
        bool required)
    {
        var projection = PostgreSqlProjection<TEntity, TResult>.Create(specQuery.Selector, metadata);
        var command = queryBuilder.LimitForSingle(
            queryBuilder.Build(projection, WithoutPagination(specQuery)));
        var result = await ReadProjectedAsync(projection, command, cancellationToken, 2);
        EnsureSingleResult(result.Length, required);
        return result.Length == 0 ? default : result[0];
    }

    private static void EnsureSingleResult(int count, bool required)
    {
        if (count > 1)
        {
            throw new InvalidOperationException("Sequence contains more than one element.");
        }

        if (required && count == 0)
        {
            throw new InvalidOperationException("Sequence contains no elements.");
        }
    }

    private async ValueTask<TEntity[]> ReadEntitiesAsync(
        PostgreSqlCommand command,
        CancellationToken cancellationToken,
        int? maximumCount = null)
    {
        await using var sqlCommand = await session.CreateCommandAsync(command, cancellationToken);
        await using var reader = await sqlCommand.ExecuteReaderAsync(cancellationToken);
        var result = new List<TEntity>();
        while ((maximumCount is null || result.Count < maximumCount) &&
               await reader.ReadAsync(cancellationToken))
        {
            result.Add(PostgreSqlProjection<TEntity, TEntity>.MaterializeEntity(reader, metadata));
        }

        return result.ToArray();
    }

    private async ValueTask<TResult[]> ReadProjectedAsync<TResult>(
        PostgreSqlProjection<TEntity, TResult> projection,
        PostgreSqlCommand command,
        CancellationToken cancellationToken,
        int? maximumCount = null)
    {
        await using var sqlCommand = await session.CreateCommandAsync(command, cancellationToken);
        await using var reader = await sqlCommand.ExecuteReaderAsync(cancellationToken);
        var result = new List<TResult>();
        while ((maximumCount is null || result.Count < maximumCount) &&
               await reader.ReadAsync(cancellationToken))
        {
            result.Add(projection.Materialize(reader));
        }

        return result.ToArray();
    }

    private async ValueTask<long> ExecuteInt64Async(
        PostgreSqlCommand command,
        CancellationToken cancellationToken)
    {
        await using var sqlCommand = await session.CreateCommandAsync(command, cancellationToken);
        var value = await sqlCommand.ExecuteScalarAsync(cancellationToken);
        return (long)value!;
    }

    private async ValueTask<bool> ExecuteBoolAsync(
        PostgreSqlCommand command,
        CancellationToken cancellationToken)
    {
        await using var sqlCommand = await session.CreateCommandAsync(command, cancellationToken);
        var value = await sqlCommand.ExecuteScalarAsync(cancellationToken);
        return (bool)value!;
    }

    private async ValueTask<long?> ExecuteAggregateAsync(
        Expression<Func<TEntity, long>> selector,
        IQuery<TEntity> query,
        string aggregate,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(selector);
        ArgumentNullException.ThrowIfNull(query);
        if (IsCustomQuery(query))
        {
            var values = query.ApplyQuery(
                    (await ReadEntitiesAsync(queryBuilder.BuildUnfiltered(), cancellationToken))
                        .AsQueryable())
                .Select(selector)
                .ToArray();
            return values.Length == 0
                ? null
                : aggregate == "MIN"
                    ? values.Min()
                    : values.Max();
        }

        await using var command = await session.CreateCommandAsync(
            queryBuilder.BuildAggregate(query, selector, aggregate),
            cancellationToken);
        var value = await command.ExecuteScalarAsync(cancellationToken);
        if (value is null || value == DBNull.Value)
        {
            return default;
        }

        return Convert.ToInt64(value);
    }

    private async ValueTask<string?> ExecuteAggregateAsync(
        Expression<Func<TEntity, string>> selector,
        IQuery<TEntity> query,
        string aggregate,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(selector);
        ArgumentNullException.ThrowIfNull(query);
        if (IsCustomQuery(query))
        {
            var values = query.ApplyQuery(
                    (await ReadEntitiesAsync(queryBuilder.BuildUnfiltered(), cancellationToken))
                        .AsQueryable())
                .Select(selector)
                .ToArray();
            return values.Length == 0
                ? null
                : aggregate == "MIN"
                    ? values.Min()
                    : values.Max();
        }

        await using var command = await session.CreateCommandAsync(
            queryBuilder.BuildAggregate(query, selector, aggregate),
            cancellationToken);
        var value = await command.ExecuteScalarAsync(cancellationToken);
        return value is null || value == DBNull.Value ? null : Convert.ToString(value);
    }

    private static Query<TEntity> WithoutPagination(IQuery<TEntity> query) =>
        new(query.Predicate, query.Orderings);

    private static Query<TEntity, TResult> WithoutPagination<TResult>(
        IQuery<TEntity, TResult> query) =>
        new(query.Predicate, query.Selector, query.Orderings);

}
