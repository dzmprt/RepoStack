using System.Linq.Expressions;

namespace RepoStack.PostgreSQL;

/// <summary>
/// Npgsql-based implementation of the RepoStack read provider contract.
/// </summary>
public class BasePostgreSQLProvider<TEntity> : IProvider<TEntity> where TEntity : class
{
    private enum ReadMode { All, First, Single, Distinct }

    private readonly bool allowClientEvaluation;
    private readonly PostgreSqlSession session;
    private readonly PostgreSqlMetadata<TEntity> metadata;
    private readonly PostgreSqlQueryBuilder<TEntity> queryBuilder;

    public BasePostgreSQLProvider(PostgreSqlOptions options, PostgreSqlSession session)
    {
        ArgumentNullException.ThrowIfNull(options);
        allowClientEvaluation = options.AllowClientSideEvaluation;
        this.session = session;
        metadata = PostgreSqlMetadata<TEntity>.Resolve(options);
        queryBuilder = new PostgreSqlQueryBuilder<TEntity>(metadata);
    }

    internal PostgreSqlMetadata<TEntity> Metadata => metadata;

    internal PostgreSqlQueryBuilder<TEntity> QueryBuilder => queryBuilder;

    internal PostgreSqlSession Session => session;

    private ValueTask<TEntity[]> ReadAsync(
        IQuery<TEntity> query, ReadMode mode, CancellationToken token)
    {
        var command = mode switch
        {
            ReadMode.First => queryBuilder.BuildFirst(query),
            ReadMode.Single => queryBuilder.BuildSingle(query),
            ReadMode.Distinct => queryBuilder.BuildDistinct(query),
            _ => queryBuilder.Build(query)
        };
        return ReadEntitiesAsync(command, token);
    }

    private ValueTask<TResult[]> ReadAsync<TResult>(
        IQuery<TEntity, TResult> query, ReadMode mode, CancellationToken token)
    {
        var projection = PostgreSqlProjection<TEntity, TResult>.Create(query.Selector, metadata);
        var command = mode switch
        {
            ReadMode.First => queryBuilder.BuildFirst(projection, query),
            ReadMode.Single => queryBuilder.BuildSingle(query, projection),
            ReadMode.Distinct => queryBuilder.BuildDistinct(projection, query),
            _ => queryBuilder.Build(projection, query)
        };
        return ReadProjectedAsync(projection, command, token);
    }

    private async ValueTask<long> CountRowsAsync(Expression<Func<TEntity, bool>>? predicate, CancellationToken token)
    {
        var command = queryBuilder.BuildFilteredCount(predicate);
        return (long)(await ExecuteScalarAsync(command, token))!;
    }

    private async ValueTask<bool> ExistsAsync(IQuery<TEntity> query, CancellationToken token)
    {
        var command = queryBuilder.BuildExists(queryBuilder.Build(query));
        return (bool)(await ExecuteScalarAsync(command, token))!;
    }

    private ValueTask<object?> AggregateAsync<T>(
        IQuery<TEntity> query, Expression<Func<TEntity, T>> selector, string operation, CancellationToken token) =>
        ExecuteScalarAsync(queryBuilder.BuildAggregate(query, selector, operation), token);

    private async ValueTask<object?> ExecuteScalarAsync(PostgreSqlCommand command, CancellationToken token)
    {
        await using var sqlCommand = await session.CreateCommandAsync(command, token);
        return await sqlCommand.ExecuteScalarAsync(token);
    }

    private protected async ValueTask<TEntity[]> ReadEntitiesAsync(
        PostgreSqlCommand command,
        CancellationToken cancellationToken)
    {
        await using var sqlCommand = await session.CreateCommandAsync(command, cancellationToken);
        await using var reader = await sqlCommand.ExecuteReaderAsync(cancellationToken);
        var result = new List<TEntity>();
        while (await reader.ReadAsync(cancellationToken))
        {
            result.Add(EntityMaterializer<TEntity>.Read(reader));
        }

        return result.ToArray();
    }

    private async ValueTask<TResult[]> ReadProjectedAsync<TResult>(
        PostgreSqlProjection<TEntity, TResult> projection,
        PostgreSqlCommand command,
        CancellationToken cancellationToken)
    {
        await using var sqlCommand = await session.CreateCommandAsync(command, cancellationToken);
        await using var reader = await sqlCommand.ExecuteReaderAsync(cancellationToken);
        var result = new List<TResult>();
        while (await reader.ReadAsync(cancellationToken))
        {
            result.Add(projection.Materialize(reader));
        }

        return result.ToArray();
    }

    internal static bool IsCustomQuery(IQuery<TEntity> query) =>
        !QueryExecutionExtensions.UsesDefaultApplication<IQuery<TEntity>, Query<TEntity>>(query);

    internal static bool IsCustomQuery<TResult>(IQuery<TEntity, TResult> query) =>
        !QueryExecutionExtensions.UsesDefaultApplication<IQuery<TEntity, TResult>, Query<TEntity, TResult>>(query);

    private async ValueTask<IQueryable<TEntity>> ClientSourceAsync(CancellationToken token)
    {
        if (!allowClientEvaluation)
            throw new NotSupportedException("Custom ApplyQuery requires AllowClientSideEvaluation and reads the entire table.");
        return (await ReadAsync(new Query<TEntity>(), ReadMode.All, token)).AsQueryable();
    }

    private async ValueTask<TEntity[]> ExecuteAsync(
        IQuery<TEntity> query, ReadMode mode, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!IsCustomQuery(query))
            return await ReadAsync(query, mode, token);

        var source = await ClientSourceAsync(token);
        return mode switch
        {
            ReadMode.Distinct => query.ApplyDistinct(source).ToArray(),
            ReadMode.First => query.ApplyWithoutPagination(source).Take(1).ToArray(),
            ReadMode.Single => query.ApplyWithoutPagination(source).Take(2).ToArray(),
            _ => query.ApplyQuery(source).ToArray()
        };
    }

    private async ValueTask<TResult[]> ExecuteAsync<TResult>(
        IQuery<TEntity, TResult> query, ReadMode mode, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(query.Selector);
        if (!IsCustomQuery(query))
            return await ReadAsync(query, mode, token);

        var source = await ClientSourceAsync(token);
        if (mode == ReadMode.Distinct)
        {
            var page = new DistinctPage<TResult>(query.Limit, query.Offset,
                projection: typeof(TResult) != typeof(TEntity) || query.Selector.Body is MemberInitExpression or NewExpression);
            foreach (var value in query.ApplyWithoutPagination(source))
            {
                token.ThrowIfCancellationRequested();
                if (page.Add(value))
                    break;
            }
            return page.ToArray();
        }

        return mode switch
        {
            ReadMode.First => query.ApplyWithoutPagination(source).Take(1).ToArray(),
            ReadMode.Single => query.ApplyWithoutPagination(source).Take(2).ToArray(),
            _ => query.ApplyQuery(source).ToArray()
        };
    }

    /// <inheritdoc/>
    public virtual ValueTask<TResult[]> ToArrayAsync<TResult>(IQuery<TEntity, TResult> specQuery, CancellationToken cancellationToken) =>
        ExecuteAsync(specQuery, ReadMode.All, cancellationToken);

    /// <inheritdoc/>
    public virtual ValueTask<TEntity[]> ToArrayAsync(Expression<Func<TEntity, bool>>? predicate,
        IQueryOrder<TEntity>[]? orderings, int? limit, int? offset, CancellationToken cancellationToken) =>
        ToArrayAsync(new Query<TEntity>(predicate, orderings, limit, offset), cancellationToken);

    /// <inheritdoc/>
    public virtual ValueTask<TEntity[]> ToArrayAsync(IQuery<TEntity> specQuery, CancellationToken cancellationToken) =>
        ExecuteAsync(specQuery, ReadMode.All, cancellationToken);

    /// <inheritdoc/>
    public virtual ValueTask<TEntity[]> ToArrayAsync(CancellationToken cancellationToken) =>
        ToArrayAsync(new Query<TEntity>(), cancellationToken);

    /// <inheritdoc/>
    public virtual ValueTask<TEntity[]> DistinctAsync(IQuery<TEntity> specQuery, CancellationToken cancellationToken) =>
        ExecuteAsync(specQuery, ReadMode.Distinct, cancellationToken);

    /// <inheritdoc/>
    public virtual ValueTask<TResult[]> DistinctAsync<TResult>(
        IQuery<TEntity, TResult> specQuery,
        CancellationToken cancellationToken) =>
        ExecuteAsync(specQuery, ReadMode.Distinct, cancellationToken);

    /// <inheritdoc/>
    public virtual async ValueTask<TResult?> FirstOrDefaultAsync<TResult>(IQuery<TEntity, TResult> specQuery, CancellationToken cancellationToken) =>
        (await ExecuteAsync(specQuery, ReadMode.First, cancellationToken)).FirstOrDefault();

    /// <inheritdoc/>
    public virtual async ValueTask<TResult> FirstAsync<TResult>(IQuery<TEntity, TResult> specQuery, CancellationToken cancellationToken) =>
        (await ExecuteAsync(specQuery, ReadMode.First, cancellationToken)).First();

    /// <inheritdoc/>
    public virtual ValueTask<TEntity?> FirstOrDefaultAsync(Expression<Func<TEntity, bool>>? predicate, CancellationToken cancellationToken) =>
        FirstOrDefaultAsync(new Query<TEntity>(predicate), cancellationToken);

    /// <inheritdoc/>
    public virtual ValueTask<TEntity> FirstAsync(Expression<Func<TEntity, bool>>? predicate, CancellationToken cancellationToken) =>
        FirstAsync(new Query<TEntity>(predicate), cancellationToken);

    /// <inheritdoc/>
    public virtual ValueTask<TEntity?> FirstOrDefaultAsync(Expression<Func<TEntity, bool>>? predicate,
        IQueryOrder<TEntity>[]? orderings, int? limit, int? offset, CancellationToken cancellationToken) =>
        FirstOrDefaultAsync(new Query<TEntity>(predicate, orderings), cancellationToken);

    /// <inheritdoc/>
    public virtual ValueTask<TEntity> FirstAsync(Expression<Func<TEntity, bool>>? predicate,
        IQueryOrder<TEntity>[]? orderings, int? limit, int? offset, CancellationToken cancellationToken) =>
        FirstAsync(new Query<TEntity>(predicate, orderings), cancellationToken);

    /// <inheritdoc/>
    public virtual async ValueTask<TEntity?> FirstOrDefaultAsync(IQuery<TEntity> specQuery, CancellationToken cancellationToken) =>
        (await ExecuteAsync(specQuery, ReadMode.First, cancellationToken)).FirstOrDefault();

    /// <inheritdoc/>
    public virtual async ValueTask<TEntity> FirstAsync(IQuery<TEntity> specQuery, CancellationToken cancellationToken) =>
        (await ExecuteAsync(specQuery, ReadMode.First, cancellationToken)).First();

    /// <inheritdoc/>
    public virtual ValueTask<TEntity?> FirstOrDefaultAsync(CancellationToken cancellationToken) =>
        FirstOrDefaultAsync(new Query<TEntity>(), cancellationToken);

    /// <inheritdoc/>
    public virtual ValueTask<TEntity> FirstAsync(CancellationToken cancellationToken) =>
        FirstAsync(new Query<TEntity>(), cancellationToken);

    /// <inheritdoc/>
    public virtual async ValueTask<TResult?> SingleOrDefaultAsync<TResult>(IQuery<TEntity, TResult> specQuery, CancellationToken cancellationToken) =>
        (await ExecuteAsync(specQuery, ReadMode.Single, cancellationToken)).SingleOrDefault();

    /// <inheritdoc/>
    public virtual ValueTask<TEntity?> SingleOrDefaultAsync(Expression<Func<TEntity, bool>>? predicate, CancellationToken cancellationToken) =>
        SingleOrDefaultAsync(new Query<TEntity>(predicate), cancellationToken);

    /// <inheritdoc/>
    public virtual ValueTask<TEntity?> SingleOrDefaultAsync(Expression<Func<TEntity, bool>>? predicate,
        IQueryOrder<TEntity>[]? orderings, int? limit, int? offset, CancellationToken cancellationToken) =>
        SingleOrDefaultAsync(new Query<TEntity>(predicate, orderings), cancellationToken);

    /// <inheritdoc/>
    public virtual async ValueTask<TEntity?> SingleOrDefaultAsync(IQuery<TEntity> specQuery, CancellationToken cancellationToken) =>
        (await ExecuteAsync(specQuery, ReadMode.Single, cancellationToken)).SingleOrDefault();

    /// <inheritdoc/>
    public virtual ValueTask<TEntity?> SingleOrDefaultAsync(CancellationToken cancellationToken) =>
        SingleOrDefaultAsync(new Query<TEntity>(), cancellationToken);

    /// <inheritdoc/>
    public virtual async ValueTask<TResult> SingleAsync<TResult>(IQuery<TEntity, TResult> specQuery, CancellationToken cancellationToken) =>
        (await ExecuteAsync(specQuery, ReadMode.Single, cancellationToken)).Single();

    /// <inheritdoc/>
    public virtual ValueTask<TEntity> SingleAsync(Expression<Func<TEntity, bool>>? predicate, CancellationToken cancellationToken) =>
        SingleAsync(new Query<TEntity>(predicate), cancellationToken);

    /// <inheritdoc/>
    public virtual async ValueTask<TEntity> SingleAsync(IQuery<TEntity> specQuery, CancellationToken cancellationToken) =>
        (await ExecuteAsync(specQuery, ReadMode.Single, cancellationToken)).Single();

    /// <inheritdoc/>
    public virtual ValueTask<TEntity> SingleAsync(CancellationToken cancellationToken) =>
        SingleAsync(new Query<TEntity>(), cancellationToken);

    /// <inheritdoc/>
    public virtual async ValueTask<long> CountAsync(IQuery<TEntity> specQuery, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(specQuery);
        return IsCustomQuery(specQuery)
            ? specQuery.ApplyWithoutPagination(await ClientSourceAsync(cancellationToken)).LongCount()
            : await CountRowsAsync(specQuery.Predicate, cancellationToken);
    }

    /// <inheritdoc/>
    public virtual ValueTask<long> CountAsync(Expression<Func<TEntity, bool>>? predicate, CancellationToken cancellationToken) =>
        CountAsync(new Query<TEntity>(predicate), cancellationToken);

    /// <inheritdoc/>
    public virtual ValueTask<long> CountAsync(CancellationToken cancellationToken) =>
        CountAsync(new Query<TEntity>(), cancellationToken);

    /// <inheritdoc/>
    public virtual async ValueTask<long> CountAsync<TResult>(IQuery<TEntity, TResult> specQuery, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(specQuery);
        ArgumentNullException.ThrowIfNull(specQuery.Selector);
        return IsCustomQuery(specQuery)
            ? specQuery.ApplyWithoutPagination(await ClientSourceAsync(cancellationToken)).LongCount()
            : await CountRowsAsync(specQuery.Predicate, cancellationToken);
    }

    /// <inheritdoc/>
    public virtual async ValueTask<bool> AnyAsync(IQuery<TEntity> specQuery, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(specQuery);
        return IsCustomQuery(specQuery)
            ? specQuery.ApplyQuery(await ClientSourceAsync(cancellationToken)).Any()
            : await ExistsAsync(specQuery, cancellationToken);
    }

    /// <inheritdoc/>
    public virtual ValueTask<bool> AnyAsync(Expression<Func<TEntity, bool>>? predicate, CancellationToken cancellationToken) =>
        AnyAsync(new Query<TEntity>(predicate), cancellationToken);

    /// <inheritdoc/>
    public virtual async ValueTask<bool> AnyAsync<TResult>(IQuery<TEntity, TResult> specQuery, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(specQuery);
        ArgumentNullException.ThrowIfNull(specQuery.Selector);
        return IsCustomQuery(specQuery)
            ? specQuery.ApplyQuery(await ClientSourceAsync(cancellationToken)).Any()
            : await ExistsAsync(new Query<TEntity>(specQuery.Predicate, specQuery.Orderings, specQuery.Limit, specQuery.Offset), cancellationToken);
    }

    /// <inheritdoc/>
    public virtual ValueTask<bool> AnyAsync(CancellationToken cancellationToken) =>
        AnyAsync(new Query<TEntity>(), cancellationToken);

    /// <inheritdoc/>
    public virtual async ValueTask<long?> MinAsync(
        Expression<Func<TEntity, long>> selector,
        IQuery<TEntity> specQuery,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(selector);
        ArgumentNullException.ThrowIfNull(specQuery);
        if (IsCustomQuery(specQuery))
        {
            var values = specQuery.ApplyQuery(await ClientSourceAsync(cancellationToken)).Select(selector);
            return values.Cast<long?>().Min();
        }
        var result = await AggregateAsync(specQuery, selector, "MIN", cancellationToken);
        return result is null or DBNull ? null : Convert.ToInt64(result);
    }

    /// <inheritdoc/>
    public virtual ValueTask<long?> MinAsync(
        Expression<Func<TEntity, long>> selector,
        CancellationToken cancellationToken) =>
        MinAsync(selector, new Query<TEntity>(), cancellationToken);

    /// <inheritdoc/>
    public virtual async ValueTask<string?> MinAsync(
        Expression<Func<TEntity, string>> selector,
        IQuery<TEntity> specQuery,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(selector);
        ArgumentNullException.ThrowIfNull(specQuery);
        if (IsCustomQuery(specQuery))
        {
            var values = specQuery.ApplyQuery(await ClientSourceAsync(cancellationToken)).Select(selector);
            return values.Min();
        }
        var result = await AggregateAsync(specQuery, selector, "MIN", cancellationToken);
        return result is null or DBNull ? null : Convert.ToString(result);
    }

    /// <inheritdoc/>
    public virtual ValueTask<string?> MinAsync(
        Expression<Func<TEntity, string>> selector,
        CancellationToken cancellationToken) =>
        MinAsync(selector, new Query<TEntity>(), cancellationToken);

    /// <inheritdoc/>
    public virtual async ValueTask<long?> MaxAsync(
        Expression<Func<TEntity, long>> selector,
        IQuery<TEntity> specQuery,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(selector);
        ArgumentNullException.ThrowIfNull(specQuery);
        if (IsCustomQuery(specQuery))
        {
            var values = specQuery.ApplyQuery(await ClientSourceAsync(cancellationToken)).Select(selector);
            return values.Cast<long?>().Max();
        }
        var result = await AggregateAsync(specQuery, selector, "MAX", cancellationToken);
        return result is null or DBNull ? null : Convert.ToInt64(result);
    }

    /// <inheritdoc/>
    public virtual ValueTask<long?> MaxAsync(
        Expression<Func<TEntity, long>> selector,
        CancellationToken cancellationToken) =>
        MaxAsync(selector, new Query<TEntity>(), cancellationToken);

    /// <inheritdoc/>
    public virtual async ValueTask<string?> MaxAsync(
        Expression<Func<TEntity, string>> selector,
        IQuery<TEntity> specQuery,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(selector);
        ArgumentNullException.ThrowIfNull(specQuery);
        if (IsCustomQuery(specQuery))
        {
            var values = specQuery.ApplyQuery(await ClientSourceAsync(cancellationToken)).Select(selector);
            return values.Max();
        }
        var result = await AggregateAsync(specQuery, selector, "MAX", cancellationToken);
        return result is null or DBNull ? null : Convert.ToString(result);
    }

    /// <inheritdoc/>
    public virtual ValueTask<string?> MaxAsync(
        Expression<Func<TEntity, string>> selector,
        CancellationToken cancellationToken) =>
        MaxAsync(selector, new Query<TEntity>(), cancellationToken);
}
