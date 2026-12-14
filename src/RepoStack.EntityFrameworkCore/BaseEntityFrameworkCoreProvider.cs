using System.Linq.Expressions;
using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace RepoStack.EntityFrameworkCore;

public class BaseEntityFrameworkCoreProvider<TEntity> : IProvider<TEntity> where TEntity : class
{
    protected readonly DbContext DbContext;

    protected readonly DbSet<TEntity> DbSet;

    public BaseEntityFrameworkCoreProvider(DbContext dbContext)
    {
        ArgumentNullException.ThrowIfNull(dbContext);
        DbContext = dbContext;
        DbSet = DbContext.Set<TEntity>();
    }

    public virtual async ValueTask<long> CountAsync(IQuery<TEntity> specQuery, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(specQuery);
        var query = QueryExecutionExtensions.UsesDefaultApplication<IQuery<TEntity>, Query<TEntity>>(specQuery)
            ? NormalizeQuery(QueryState<TEntity>.ApplyOrdered(CreateSource(), specQuery.Predicate, []))
            : NormalizeQuery(specQuery.ApplyWithoutPagination(CreateSource()));
        return await query.LongCountAsync(cancellationToken);
    }

    public virtual ValueTask<long> CountAsync(Expression<Func<TEntity, bool>>? predicate,
        CancellationToken cancellationToken) => CountAsync(new Query<TEntity>(predicate), cancellationToken);

    public virtual async ValueTask<long> CountAsync<TResult>(IQuery<TEntity, TResult> specQuery, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(specQuery);
        ArgumentNullException.ThrowIfNull(specQuery.Selector);
        return !QueryExecutionExtensions.UsesDefaultApplication<IQuery<TEntity, TResult>, Query<TEntity, TResult>>(specQuery)
            ? await NormalizeQuery(specQuery.ApplyWithoutPagination(CreateSource()))
                .LongCountAsync(cancellationToken)
            : await NormalizeQuery(QueryState<TEntity>.ApplyOrdered(CreateSource(), specQuery.Predicate, []))
                .LongCountAsync(cancellationToken);
    }

    public virtual async ValueTask<long> CountAsync(CancellationToken cancellationToken)
    {
        return await CreateSource().LongCountAsync(cancellationToken);
    }

    public virtual async ValueTask<TResult?> FirstOrDefaultAsync<TResult>(IQuery<TEntity, TResult> specQuery, CancellationToken cancellationToken)
    {
        var query = NormalizeQuery(specQuery.ApplyForFirst(CreateSource(), KeySelectors(required: false)));
        return await query.FirstOrDefaultAsync(cancellationToken);
    }

    public virtual async ValueTask<TResult> FirstAsync<TResult>(
        IQuery<TEntity, TResult> specQuery,
        CancellationToken cancellationToken)
    {
        var query = NormalizeQuery(specQuery.ApplyForFirst(CreateSource(), KeySelectors(required: false)));
        return await query.FirstAsync(cancellationToken);
    }

    public virtual async ValueTask<TEntity?> FirstOrDefaultAsync(IQuery<TEntity> specQuery, CancellationToken cancellationToken)
    {
        var query = NormalizeQuery(specQuery.ApplyForFirst(CreateSource(), KeySelectors(required: false)));
        return await query.FirstOrDefaultAsync(cancellationToken);
    }

    public virtual async ValueTask<TEntity> FirstAsync(CancellationToken cancellationToken)
    {
        return await FirstAsync(new Query<TEntity>(), cancellationToken);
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
        ArgumentNullException.ThrowIfNull(specQuery);
        if (specQuery.Orderings.Count == 0 && !specQuery.Limit.HasValue && !specQuery.Offset.HasValue)
        {
            return await NormalizeQuery(specQuery.ApplyDistinct(CreateSource()))
                .ToArrayAsync(cancellationToken);
        }

        var page = new DistinctPage<TEntity>(specQuery.Limit, specQuery.Offset, projection: false);
        var source = NormalizeQuery(StablePage(specQuery).ApplyWithoutPagination(CreateSource()));
        await foreach (var value in source.AsAsyncEnumerable().WithCancellation(cancellationToken))
        {
            if (page.Add(value))
                break;
        }
        return page.ToArray();
    }

    public virtual async ValueTask<TResult[]> DistinctAsync<TResult>(
        IQuery<TEntity, TResult> specQuery,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(specQuery);
        ArgumentNullException.ThrowIfNull(specQuery.Selector);
        if (specQuery.Orderings.Count == 0 && !specQuery.Limit.HasValue && !specQuery.Offset.HasValue)
        {
            return await NormalizeQuery(specQuery.ApplyDistinct(CreateSource()))
                .ToArrayAsync(cancellationToken);
        }

        var page = new DistinctPage<TResult>(specQuery.Limit, specQuery.Offset,
            projection: typeof(TResult) != typeof(TEntity) || specQuery.Selector.Body is MemberInitExpression or NewExpression);
        var source = NormalizeQuery(StablePage(specQuery).ApplyWithoutPagination(CreateSource()));
        await foreach (var value in source.AsAsyncEnumerable().WithCancellation(cancellationToken))
        {
            if (page.Add(value))
                break;
        }
        return page.ToArray();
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
        if (!QueryExecutionExtensions.UsesDefaultApplication<IQuery<TEntity, TResult>, Query<TEntity, TResult>>(specQuery))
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
        return await CreateSource().ToArrayAsync(cancellationToken);
    }

    public virtual async ValueTask<TEntity?> FirstOrDefaultAsync(CancellationToken cancellationToken)
    {
        return await FirstOrDefaultAsync(new Query<TEntity>(), cancellationToken);
    }

    public virtual async ValueTask<TEntity?> SingleOrDefaultAsync(CancellationToken cancellationToken)
    {
        return await CreateSource().SingleOrDefaultAsync(cancellationToken);
    }

    public virtual async ValueTask<bool> AnyAsync(CancellationToken cancellationToken)
    {
        return await CreateSource().AnyAsync(cancellationToken);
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
        var query = NormalizeQuery(specQuery.ApplyForFirst(CreateSource(), KeySelectors(required: false)));
        return await query.FirstAsync(cancellationToken);
    }

    public virtual ValueTask<TEntity> SingleAsync(Expression<Func<TEntity, bool>>? predicate,
        CancellationToken cancellationToken) => SingleAsync(new Query<TEntity>(predicate), cancellationToken);

    public virtual async ValueTask<TEntity> SingleAsync(CancellationToken cancellationToken)
    {
        return await CreateSource().SingleAsync(cancellationToken);
    }

    public virtual async ValueTask<TResult> SingleAsync<TResult>(IQuery<TEntity, TResult> specQuery, CancellationToken cancellationToken)
    {
        var query = CreateQueryByQueryWithProjectionWithoutPagination(specQuery);
        return await query.SingleAsync(cancellationToken);
    }

    private IQuery<TEntity> StablePage(IQuery<TEntity> query)
    {
        if ((!query.Limit.HasValue && !query.Offset.HasValue) ||
            !QueryExecutionExtensions.UsesDefaultApplication<IQuery<TEntity>, Query<TEntity>>(query))
            return query;

        var orders = QueryPaging.Stable(query.Orderings, KeySelectors());
        return ReferenceEquals(orders, query.Orderings)
            ? query
            : new Query<TEntity>(query.Predicate, orders, query.Limit, query.Offset);
    }

    private IQuery<TEntity, TResult> StablePage<TResult>(IQuery<TEntity, TResult> query)
    {
        if ((!query.Limit.HasValue && !query.Offset.HasValue) ||
            !QueryExecutionExtensions.UsesDefaultApplication<IQuery<TEntity, TResult>, Query<TEntity, TResult>>(query))
            return query;

        var orders = QueryPaging.Stable(query.Orderings, KeySelectors());
        return ReferenceEquals(orders, query.Orderings)
            ? query
            : new Query<TEntity, TResult>(query.Predicate, query.Selector, orders, query.Limit, query.Offset);
    }

    // The same CLR type can have different keys in different EF models.
    private static readonly ConditionalWeakTable<IKey, LambdaExpression[]> Selectors = new();

    private LambdaExpression[] KeySelectors(bool required = true)
    {
        var key = DbSet.EntityType.FindPrimaryKey();
        if (key is null && !required)
            return [];
        if (key is null)
            throw new NotSupportedException("Paged queries require a primary key.");
        return Selectors.GetValue(key, static key =>
        {
            var row = Expression.Parameter(typeof(TEntity), "row");
            return key.Properties.Select(property =>
            {
                Expression value = property.PropertyInfo is { } member
                    ? Expression.Property(row, member)
                    : Expression.Call(typeof(EF), nameof(EF.Property), [property.ClrType], row, Expression.Constant(property.Name));
                return Expression.Lambda(value, row);
            }).ToArray();
        });
    }

    private protected IQueryable<TEntity> CreateQueryByQuery(IQuery<TEntity> query)
    {
        ArgumentNullException.ThrowIfNull(query);
        return NormalizeQuery(StablePage(query).ApplyQuery(CreateSource()));
    }

    private IQueryable<TResult> CreateQueryByQueryWithProjection<TResult>(IQuery<TEntity, TResult> query)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (query.Selector == null)
        {
            throw new ArgumentNullException(nameof(query.Selector));
        }

        return NormalizeQuery(StablePage(query).ApplyQuery(CreateSource()));
    }

    internal IQueryable<T> NormalizeQuery<T>(IQueryable<T> query)
    {
        query = query.Rewrite(RemoveTracking.Instance);
        return Semantics is { } visitor ? query.Rewrite(visitor) : query;
    }

    private Expression<TDelegate> NormalizeSelector<TDelegate>(Expression<TDelegate> selector) =>
        Semantics is { } visitor ? (Expression<TDelegate>)visitor.Visit(selector) : selector;

    private ExpressionVisitor? Semantics => DbContext.Database.ProviderName switch
    {
        "Npgsql.EntityFrameworkCore.PostgreSQL" => PostgreSqlQuerySemantics.Instance,
        "Microsoft.EntityFrameworkCore.Sqlite" => SqliteQuerySemantics.Instance,
        _ => null
    };

    private protected IQueryable<TEntity> CreateSource() => DbSet.AsNoTracking();

    // A custom specification can append AsTracking even before a projection.
    private sealed class RemoveTracking : ExpressionVisitor
    {
        internal static readonly RemoveTracking Instance = new();

        protected override Expression VisitMethodCall(MethodCallExpression node) =>
            node.Method.DeclaringType == typeof(EntityFrameworkQueryableExtensions) &&
            node.Method.Name == nameof(EntityFrameworkQueryableExtensions.AsTracking)
                ? Visit(node.Arguments[0])
                : base.VisitMethodCall(node);
    }

    private protected IQueryable<TEntity> CreateQueryWithoutPagination(IQuery<TEntity> query)
    {
        ArgumentNullException.ThrowIfNull(query);
        return query.GetType() == typeof(Query<TEntity>)
            ? NormalizeQuery(QueryState<TEntity>.ApplyOrdered(CreateSource(), query.Predicate, query.Orderings))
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
            ? NormalizeQuery(QueryState<TEntity>.ApplyOrdered(CreateSource(), query.Predicate, query.Orderings)
                .Select(query.Selector))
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