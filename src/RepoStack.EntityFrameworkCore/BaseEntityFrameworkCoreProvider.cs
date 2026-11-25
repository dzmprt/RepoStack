using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;

namespace RepoStack.EntityFrameworkCore;

public class BaseEntityFrameworkCoreProvider<TEntity> : IProvider<TEntity> where TEntity : class
{
    protected readonly DbContext DbContext;

    protected readonly DbSet<TEntity> DbSet;

    protected readonly bool AsNoTracing;

    public BaseEntityFrameworkCoreProvider(DbContext dbContext, bool useAsNoTracing = true)
    {
        ArgumentNullException.ThrowIfNull(dbContext);
        DbContext = dbContext;
        DbSet = DbContext.Set<TEntity>();
        AsNoTracing = useAsNoTracing;
    }

    public virtual async ValueTask<long> CountAsync(IQuery<TEntity> specQuery, CancellationToken cancellationToken)
    {
        var query = CreateQueryWithoutPagination(specQuery);
        return await query.LongCountAsync(cancellationToken);
    }

    public virtual ValueTask<long> CountAsync(Expression<Func<TEntity, bool>>? predicate,
        CancellationToken cancellationToken) => CountAsync(new Query<TEntity>(predicate), cancellationToken);

    public virtual async ValueTask<long> CountAsync<TResult>(IQuery<TEntity, TResult> specQuery, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(specQuery);
        return specQuery.GetType() != typeof(Query<TEntity, TResult>)
            ? await NormalizeQuery(specQuery.ApplyWithoutPagination(CreateSource()))
                .LongCountAsync(cancellationToken)
            : await CreateQueryByQuery(
                    new Query<TEntity>(specQuery.Predicate, specQuery.Orderings))
                .LongCountAsync(cancellationToken);
    }

    public virtual async ValueTask<long> CountAsync(CancellationToken cancellationToken)
    {
        var queryable = DbSet.AsQueryable();
        return await queryable.LongCountAsync(cancellationToken);
    }

    public virtual async ValueTask<TResult?> FirstOrDefaultAsync<TResult>(IQuery<TEntity, TResult> specQuery, CancellationToken cancellationToken)
    {
        var query = CreateQueryByQueryWithProjectionWithoutPagination(specQuery);
        return await query.FirstOrDefaultAsync(cancellationToken);
    }

    public virtual async ValueTask<TResult> FirstAsync<TResult>(
        IQuery<TEntity, TResult> specQuery,
        CancellationToken cancellationToken)
    {
        var query = CreateQueryByQueryWithProjectionWithoutPagination(specQuery);
        return await query.FirstAsync(cancellationToken);
    }

    public virtual async ValueTask<TEntity?> FirstOrDefaultAsync(IQuery<TEntity> specQuery, CancellationToken cancellationToken)
    {
        var query = CreateQueryWithoutPagination(specQuery);
        return await query.FirstOrDefaultAsync(cancellationToken);
    }

    public virtual async ValueTask<TEntity> FirstAsync(CancellationToken cancellationToken)
    {
        var query = CreateSource();
        return await query.FirstAsync(cancellationToken);
    }

    public virtual ValueTask<TEntity?> FirstOrDefaultAsync(Expression<Func<TEntity, bool>>? predicate,
        IQueryOrder<TEntity>[]? orderings, int? limit, int? offset, CancellationToken cancellationToken) =>
        FirstOrDefaultAsync(new Query<TEntity>(predicate, orderings), cancellationToken);

    public virtual ValueTask<TEntity> FirstAsync(
        Expression<Func<TEntity, bool>>? predicate,
        IQueryOrder<TEntity>[]? orderings,
        int? limit,
        int? offset,
        CancellationToken cancellationToken) =>
        FirstAsync(new Query<TEntity>(predicate, orderings), cancellationToken);

    public virtual ValueTask<TEntity?> FirstOrDefaultAsync(Expression<Func<TEntity, bool>>? predicate,
        CancellationToken cancellationToken) => FirstOrDefaultAsync(new Query<TEntity>(predicate), cancellationToken);

    public virtual ValueTask<TEntity> FirstAsync(
        Expression<Func<TEntity, bool>>? predicate,
        CancellationToken cancellationToken) =>
        FirstAsync(new Query<TEntity>(predicate), cancellationToken);

    public virtual async ValueTask<TResult?> SingleOrDefaultAsync<TResult>(IQuery<TEntity, TResult> specQuery, CancellationToken cancellationToken)
    {
        var query = CreateQueryByQueryWithProjectionWithoutPagination(specQuery);
        return await query.SingleOrDefaultAsync(cancellationToken);
    }

    public virtual async ValueTask<TEntity?> SingleOrDefaultAsync(IQuery<TEntity> specQuery, CancellationToken cancellationToken)
    {
        var query = CreateQueryWithoutPagination(specQuery);
        return await query.SingleOrDefaultAsync(cancellationToken);
    }

    public virtual ValueTask<TEntity?> SingleOrDefaultAsync(Expression<Func<TEntity, bool>>? predicate,
        IQueryOrder<TEntity>[]? orderings, int? limit, int? offset, CancellationToken cancellationToken) =>
        SingleOrDefaultAsync(new Query<TEntity>(predicate, orderings), cancellationToken);

    public virtual ValueTask<TEntity?> SingleOrDefaultAsync(Expression<Func<TEntity, bool>>? predicate,
        CancellationToken cancellationToken) => SingleOrDefaultAsync(new Query<TEntity>(predicate), cancellationToken);

    public virtual async ValueTask<TResult[]> ToArrayAsync<TResult>(IQuery<TEntity, TResult> specQuery, CancellationToken cancellationToken)
    {
        var query = CreateQueryByQueryWithProjection(specQuery);
        return await query.ToArrayAsync(cancellationToken);
    }

    public virtual async ValueTask<TEntity[]> DistinctAsync(
        IQuery<TEntity> specQuery,
        CancellationToken cancellationToken)
    {
        if (specQuery.Orderings.Count == 0)
        {
            return await NormalizeQuery(specQuery.ApplyDistinct(CreateSource()))
                .ToArrayAsync(cancellationToken);
        }

        var values = await NormalizeQuery(specQuery.ApplyWithoutPagination(CreateSource()))
            .ToArrayAsync(cancellationToken);
        return ApplyPagination(values.Distinct(), specQuery.Limit, specQuery.Offset)
            .ToArray();
    }

    public virtual async ValueTask<TResult[]> DistinctAsync<TResult>(
        IQuery<TEntity, TResult> specQuery,
        CancellationToken cancellationToken)
    {
        if (specQuery.Orderings.Count == 0)
        {
            return await NormalizeQuery(specQuery.ApplyDistinct(CreateSource()))
                .ToArrayAsync(cancellationToken);
        }

        var values = await NormalizeQuery(specQuery.ApplyWithoutPagination(CreateSource()))
            .ToArrayAsync(cancellationToken);
        return ApplyPagination(values.Distinct(), specQuery.Limit, specQuery.Offset)
            .ToArray();
    }

    public virtual async ValueTask<TEntity[]> ToArrayAsync(IQuery<TEntity> specQuery, CancellationToken cancellationToken)
    {
        var query = CreateQueryByQuery(specQuery);
        return await query.ToArrayAsync(cancellationToken);
    }

    public virtual ValueTask<TEntity[]> ToArrayAsync(Expression<Func<TEntity, bool>>? predicate,
        IQueryOrder<TEntity>[]? orderings, int? limit, int? offset, CancellationToken cancellationToken) =>
        ToArrayAsync(new Query<TEntity>(predicate, orderings, limit, offset), cancellationToken);

    public virtual async ValueTask<bool> AnyAsync(IQuery<TEntity> specQuery, CancellationToken cancellationToken)
    {
        var query = CreateQueryByQuery(specQuery);
        return await query.AnyAsync(cancellationToken);
    }

    public virtual ValueTask<long?> MinAsync(
        Expression<Func<TEntity, long>> selector,
        IQuery<TEntity> specQuery,
        CancellationToken cancellationToken) =>
        AggregateAsync(selector, specQuery, minimum: true, cancellationToken);

    public virtual ValueTask<long?> MinAsync(
        Expression<Func<TEntity, long>> selector,
        CancellationToken cancellationToken) =>
        MinAsync(selector, new Query<TEntity>(), cancellationToken);

    public virtual async ValueTask<string?> MinAsync(
        Expression<Func<TEntity, string>> selector,
        IQuery<TEntity> specQuery,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(selector);
        ArgumentNullException.ThrowIfNull(specQuery);
        return await CreateQueryByQuery(specQuery).Select(NormalizeSelector(selector)).MinAsync(cancellationToken);
    }

    public virtual ValueTask<string?> MinAsync(
        Expression<Func<TEntity, string>> selector,
        CancellationToken cancellationToken) =>
        MinAsync(selector, new Query<TEntity>(), cancellationToken);

    public virtual ValueTask<long?> MaxAsync(
        Expression<Func<TEntity, long>> selector,
        IQuery<TEntity> specQuery,
        CancellationToken cancellationToken) =>
        AggregateAsync(selector, specQuery, minimum: false, cancellationToken);

    public virtual ValueTask<long?> MaxAsync(
        Expression<Func<TEntity, long>> selector,
        CancellationToken cancellationToken) =>
        MaxAsync(selector, new Query<TEntity>(), cancellationToken);

    public virtual async ValueTask<string?> MaxAsync(
        Expression<Func<TEntity, string>> selector,
        IQuery<TEntity> specQuery,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(selector);
        ArgumentNullException.ThrowIfNull(specQuery);
        return await CreateQueryByQuery(specQuery).Select(NormalizeSelector(selector)).MaxAsync(cancellationToken);
    }

    public virtual ValueTask<string?> MaxAsync(
        Expression<Func<TEntity, string>> selector,
        CancellationToken cancellationToken) =>
        MaxAsync(selector, new Query<TEntity>(), cancellationToken);

    public virtual ValueTask<bool> AnyAsync(Expression<Func<TEntity, bool>>? predicate,
        CancellationToken cancellationToken) => AnyAsync(new Query<TEntity>(predicate), cancellationToken);

    public virtual async ValueTask<bool> AnyAsync<TResult>(IQuery<TEntity, TResult> specQuery, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(specQuery);
        ArgumentNullException.ThrowIfNull(specQuery.Selector);
        if (specQuery.GetType() != typeof(Query<TEntity, TResult>))
        {
            return await CreateQueryByQueryWithProjection(specQuery).AnyAsync(cancellationToken);
        }

        var query = CreateQueryByQuery(new Query<TEntity>(
            specQuery.Predicate,
            specQuery.Orderings,
            specQuery.Limit,
            specQuery.Offset));
        return await query.AnyAsync(cancellationToken);
    }

    public virtual async ValueTask<TEntity[]> ToArrayAsync(CancellationToken cancellationToken)
    {
        var query = DbSet.AsQueryable();
        if (AsNoTracing)
        {
            query = query.AsNoTracking();
        }

        return await query.ToArrayAsync(cancellationToken);
    }

    public virtual async ValueTask<TEntity?> FirstOrDefaultAsync(CancellationToken cancellationToken)
    {
        var query = DbSet.AsQueryable();
        if (AsNoTracing)
        {
            query = query.AsNoTracking();
        }

        return await query.FirstOrDefaultAsync(cancellationToken);
    }

    public virtual async ValueTask<TEntity?> SingleOrDefaultAsync(CancellationToken cancellationToken)
    {
        var query = DbSet.AsQueryable();
        if (AsNoTracing)
        {
            query = query.AsNoTracking();
        }

        return await query.SingleOrDefaultAsync(cancellationToken);
    }

    public virtual async ValueTask<bool> AnyAsync(CancellationToken cancellationToken)
    {
        var query = DbSet.AsQueryable();
        if (AsNoTracing)
        {
            query = query.AsNoTracking();
        }

        return await query.AnyAsync(cancellationToken);
    }

    public virtual async ValueTask<TEntity> SingleAsync(IQuery<TEntity> specQuery, CancellationToken cancellationToken)
    {
        var query = CreateQueryWithoutPagination(specQuery);
        return await query.SingleAsync(cancellationToken);
    }

    public virtual async ValueTask<TEntity> FirstAsync(
        IQuery<TEntity> specQuery,
        CancellationToken cancellationToken)
    {
        var query = CreateQueryWithoutPagination(specQuery);
        return await query.FirstAsync(cancellationToken);
    }

    public virtual ValueTask<TEntity> SingleAsync(Expression<Func<TEntity, bool>>? predicate,
        CancellationToken cancellationToken) => SingleAsync(new Query<TEntity>(predicate), cancellationToken);

    public virtual async ValueTask<TEntity> SingleAsync(CancellationToken cancellationToken)
    {
        var query = DbSet.AsQueryable();

        if (AsNoTracing)
        {
            query = query.AsNoTracking();
        }

        return await query.SingleAsync(cancellationToken);
    }

    public virtual async ValueTask<TResult> SingleAsync<TResult>(IQuery<TEntity, TResult> specQuery, CancellationToken cancellationToken)
    {
        var query = CreateQueryByQueryWithProjectionWithoutPagination(specQuery);
        return await query.SingleAsync(cancellationToken);
    }

    private IQueryable<TEntity> CreateQueryByQuery(IQuery<TEntity> query)
    {
        ArgumentNullException.ThrowIfNull(query);
        return NormalizeQuery(query.ApplyQuery(CreateSource()));
    }

    private IQueryable<TResult> CreateQueryByQueryWithProjection<TResult>(IQuery<TEntity, TResult> query)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (query.Selector == null)
        {
            throw new ArgumentNullException(nameof(query.Selector));
        }

        return NormalizeQuery(query.ApplyQuery(CreateSource()));
    }

    internal IQueryable<T> NormalizeQuery<T>(IQueryable<T> query) =>
        UsesPostgreSql ? query.Rewrite(PostgreSqlQuerySemantics.Instance) : query;

    private Expression<TDelegate> NormalizeSelector<TDelegate>(Expression<TDelegate> selector) =>
        UsesPostgreSql ? (Expression<TDelegate>)PostgreSqlQuerySemantics.Instance.Visit(selector) : selector;

    private bool UsesPostgreSql => DbContext.Database.ProviderName == "Npgsql.EntityFrameworkCore.PostgreSQL";

    private IQueryable<TEntity> CreateSource()
    {
        var queryable = DbSet.AsQueryable();
        return AsNoTracing ? queryable.AsNoTracking() : queryable;
    }

    private static Query<TEntity> WithoutPagination(IQuery<TEntity> query)
    {
        ArgumentNullException.ThrowIfNull(query);
        return new Query<TEntity>(query.Predicate, query.Orderings);
    }

    private static Query<TEntity, TResult> WithoutPagination<TResult>(
        IQuery<TEntity, TResult> query)
    {
        ArgumentNullException.ThrowIfNull(query);
        return new Query<TEntity, TResult>(query.Predicate, query.Selector, query.Orderings);
    }

    private static IEnumerable<TResult> ApplyPagination<TResult>(
        IEnumerable<TResult> values,
        int? limit,
        int? offset)
    {
        if (offset.HasValue)
        {
            values = values.Skip(offset.Value);
        }

        return limit.HasValue ? values.Take(limit.Value) : values;
    }

    private IQueryable<TEntity> CreateQueryWithoutPagination(IQuery<TEntity> query)
    {
        ArgumentNullException.ThrowIfNull(query);
        return query.GetType() == typeof(Query<TEntity>)
            ? CreateQueryByQuery(WithoutPagination(query))
            : NormalizeQuery(query.ApplyWithoutPagination(CreateSource()));
    }

    private IQueryable<TResult> CreateQueryByQueryWithProjectionWithoutPagination<TResult>(
        IQuery<TEntity, TResult> query)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (query.Selector is null)
        {
            throw new ArgumentNullException(nameof(query.Selector));
        }

        return query.GetType() == typeof(Query<TEntity, TResult>)
            ? CreateQueryByQueryWithProjection(WithoutPagination(query))
            : NormalizeQuery(query.ApplyWithoutPagination(CreateSource()));
    }

    private async ValueTask<long?> AggregateAsync(
        Expression<Func<TEntity, long>> selector,
        IQuery<TEntity> specQuery,
        bool minimum,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(selector);
        ArgumentNullException.ThrowIfNull(specQuery);
        var parameter = selector.Parameters[0];
        var nullableSelector = Expression.Lambda<Func<TEntity, long?>>(
            Expression.Convert(selector.Body, typeof(long?)),
            parameter);
        var query = CreateQueryByQuery(specQuery).Select(NormalizeSelector(nullableSelector));
        return minimum
            ? await query.MinAsync(cancellationToken)
            : await query.MaxAsync(cancellationToken);
    }
}