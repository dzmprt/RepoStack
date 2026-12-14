using System.Linq.Expressions;
using MongoDB.Driver;
using MongoDB.Driver.Linq;

namespace RepoStack.MongoDB;

/// <summary>
/// MongoDB implementation of the RepoStack read provider contract.
/// </summary>
public class BaseMongoDBProvider<TEntity> : IProvider<TEntity> where TEntity : class
{
    private readonly MongoDBTransactionManager transactionManager;

    protected readonly IMongoCollection<TEntity> Collection;

    public BaseMongoDBProvider(
        IMongoDatabase database,
        MongoDBOptions options,
        MongoDBTransactionManager transactionManager)
    {
        ArgumentNullException.ThrowIfNull(database);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(transactionManager);

        this.transactionManager = transactionManager;
        Collection = database.GetCollection<TEntity>(options.CollectionNameResolver(typeof(TEntity)));
    }

    public virtual async ValueTask<TEntity[]> ToArrayAsync(
        IQuery<TEntity> specQuery,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(specQuery);
        return (await CreateQuery(specQuery).ToListAsync(cancellationToken)).ToArray();
    }

    public virtual ValueTask<TEntity[]> ToArrayAsync(
        Expression<Func<TEntity, bool>>? predicate,
        IQueryOrder<TEntity>[]? orderings,
        int? limit,
        int? offset,
        CancellationToken cancellationToken) =>
        ToArrayAsync(new Query<TEntity>(predicate, orderings, limit, offset), cancellationToken);

    public virtual async ValueTask<TEntity[]> ToArrayAsync(CancellationToken cancellationToken) =>
        (await CreateQueryable().ToListAsync(cancellationToken)).ToArray();

    public virtual async ValueTask<TEntity[]> DistinctAsync(
        IQuery<TEntity> specQuery,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(specQuery);
        var page = new DistinctPage<TEntity>(specQuery.Limit, specQuery.Offset, projection: false);
        var source = MongoQuerySemantics.Normalize(StablePage(specQuery).ApplyWithoutPagination(CreateQueryable()));
        using var cursor = await source.ToCursorAsync(cancellationToken);
        while (await cursor.MoveNextAsync(cancellationToken))
        {
            foreach (var value in cursor.Current)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (page.Add(value))
                    return page.ToArray();
            }
        }
        return page.ToArray();
    }

    public virtual async ValueTask<TResult[]> ToArrayAsync<TResult>(
        IQuery<TEntity, TResult> specQuery,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(specQuery);
        return (await CreateQuery(specQuery).ToListAsync(cancellationToken)).ToArray();
    }

    public virtual async ValueTask<TResult[]> DistinctAsync<TResult>(
        IQuery<TEntity, TResult> specQuery,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(specQuery);
        ArgumentNullException.ThrowIfNull(specQuery.Selector);
        var page = new DistinctPage<TResult>(specQuery.Limit, specQuery.Offset,
            projection: typeof(TResult) != typeof(TEntity) || specQuery.Selector.Body is MemberInitExpression or NewExpression);
        var source = MongoQuerySemantics.Normalize(StablePage(specQuery).ApplyWithoutPagination(CreateQueryable()));
        using var cursor = await source.ToCursorAsync(cancellationToken);
        while (await cursor.MoveNextAsync(cancellationToken))
        {
            foreach (var value in cursor.Current)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (page.Add(value))
                    return page.ToArray();
            }
        }
        return page.ToArray();
    }

    public virtual async ValueTask<TEntity?> FirstOrDefaultAsync(
        IQuery<TEntity> specQuery,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(specQuery);
        return await MongoQuerySemantics.Normalize(specQuery.ApplyForFirst(CreateQueryable(), KeySelectors(required: false)))
            .FirstOrDefaultAsync(cancellationToken);
    }

    public virtual async ValueTask<TEntity> FirstAsync(
        IQuery<TEntity> specQuery,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(specQuery);
        return await MongoQuerySemantics.Normalize(specQuery.ApplyForFirst(CreateQueryable(), KeySelectors(required: false)))
            .FirstAsync(cancellationToken);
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

    public virtual async ValueTask<TEntity?> FirstOrDefaultAsync(CancellationToken cancellationToken) =>
        await FirstOrDefaultAsync(new Query<TEntity>(), cancellationToken);

    public virtual async ValueTask<TEntity> FirstAsync(CancellationToken cancellationToken) =>
        await FirstAsync(new Query<TEntity>(), cancellationToken);

    public virtual async ValueTask<TResult?> FirstOrDefaultAsync<TResult>(
        IQuery<TEntity, TResult> specQuery,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(specQuery);
        return await MongoQuerySemantics.Normalize(specQuery.ApplyForFirst(CreateQueryable(), KeySelectors(required: false)))
            .FirstOrDefaultAsync(cancellationToken);
    }

    public virtual async ValueTask<TResult> FirstAsync<TResult>(
        IQuery<TEntity, TResult> specQuery,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(specQuery);
        return await MongoQuerySemantics.Normalize(specQuery.ApplyForFirst(CreateQueryable(), KeySelectors(required: false)))
            .FirstAsync(cancellationToken);
    }

    public virtual async ValueTask<TEntity?> SingleOrDefaultAsync(
        IQuery<TEntity> specQuery,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(specQuery);
        return await MongoQuerySemantics.Normalize(specQuery.ApplyWithoutPagination(CreateQueryable()))
            .SingleOrDefaultAsync(cancellationToken);
    }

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

    public virtual async ValueTask<TEntity?> SingleOrDefaultAsync(CancellationToken cancellationToken) =>
        await CreateQueryable().SingleOrDefaultAsync(cancellationToken);

    public virtual async ValueTask<TResult?> SingleOrDefaultAsync<TResult>(
        IQuery<TEntity, TResult> specQuery,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(specQuery);
        ArgumentNullException.ThrowIfNull(specQuery.Selector);
        return await MongoQuerySemantics.Normalize(specQuery.ApplyWithoutPagination(CreateQueryable()))
            .SingleOrDefaultAsync(cancellationToken);
    }

    public virtual async ValueTask<TEntity> SingleAsync(
        IQuery<TEntity> specQuery,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(specQuery);
        return await MongoQuerySemantics.Normalize(specQuery.ApplyWithoutPagination(CreateQueryable()))
            .SingleAsync(cancellationToken);
    }

    public virtual ValueTask<TEntity> SingleAsync(
        Expression<Func<TEntity, bool>>? predicate,
        CancellationToken cancellationToken) =>
        SingleAsync(new Query<TEntity>(predicate), cancellationToken);

    public virtual async ValueTask<TEntity> SingleAsync(CancellationToken cancellationToken) =>
        await CreateQueryable().SingleAsync(cancellationToken);

    public virtual async ValueTask<TResult> SingleAsync<TResult>(
        IQuery<TEntity, TResult> specQuery,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(specQuery);
        ArgumentNullException.ThrowIfNull(specQuery.Selector);
        return await MongoQuerySemantics.Normalize(specQuery.ApplyWithoutPagination(CreateQueryable()))
            .SingleAsync(cancellationToken);
    }

    public virtual async ValueTask<long> CountAsync(
        IQuery<TEntity> specQuery,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(specQuery);
        var query = IsCustomQuery(specQuery)
            ? MongoQuerySemantics.Normalize(specQuery.ApplyWithoutPagination(CreateQueryable()))
            : CreateCountQuery(specQuery.Predicate);
        return await query.LongCountAsync(cancellationToken);
    }

    public virtual ValueTask<long> CountAsync(
        Expression<Func<TEntity, bool>>? predicate,
        CancellationToken cancellationToken) =>
        CountAsync(new Query<TEntity>(predicate), cancellationToken);

    public virtual async ValueTask<long> CountAsync(CancellationToken cancellationToken) =>
        await CreateQueryable().LongCountAsync(cancellationToken);

    public virtual async ValueTask<long> CountAsync<TResult>(
        IQuery<TEntity, TResult> specQuery,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(specQuery);
        ArgumentNullException.ThrowIfNull(specQuery.Selector);
        if (IsCustomQuery(specQuery))
        {
            return await MongoQuerySemantics.Normalize(specQuery.ApplyWithoutPagination(CreateQueryable()))
                .LongCountAsync(cancellationToken);
        }

        return await CreateCountQuery(specQuery.Predicate)
            .LongCountAsync(cancellationToken);
    }

    public virtual async ValueTask<bool> AnyAsync(
        IQuery<TEntity> specQuery,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(specQuery);
        return await CreateQuery(specQuery).AnyAsync(cancellationToken);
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
            return await CreateQuery(specQuery)
                .AnyAsync(cancellationToken);
        }

        return await CreateQuery(new Query<TEntity>(
                specQuery.Predicate,
                specQuery.Orderings,
                specQuery.Limit,
                specQuery.Offset))
            .AnyAsync(cancellationToken);
    }

    public virtual async ValueTask<bool> AnyAsync(CancellationToken cancellationToken) =>
        await CreateQueryable().AnyAsync(cancellationToken);

    public virtual ValueTask<long?> MinAsync(
        Expression<Func<TEntity, long>> selector,
        IQuery<TEntity> specQuery,
        CancellationToken cancellationToken) =>
        AggregateAsync(selector, specQuery, minimum: true, cancellationToken);

    public virtual ValueTask<long?> MinAsync(
        Expression<Func<TEntity, long>> selector,
        CancellationToken cancellationToken) =>
        MinAsync(selector, new Query<TEntity>(), cancellationToken);

    public virtual ValueTask<string?> MinAsync(
        Expression<Func<TEntity, string>> selector,
        IQuery<TEntity> specQuery,
        CancellationToken cancellationToken) =>
        AggregateAsync(selector, specQuery, minimum: true, cancellationToken);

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

    public virtual ValueTask<string?> MaxAsync(
        Expression<Func<TEntity, string>> selector,
        IQuery<TEntity> specQuery,
        CancellationToken cancellationToken) =>
        AggregateAsync(selector, specQuery, minimum: false, cancellationToken);

    public virtual ValueTask<string?> MaxAsync(
        Expression<Func<TEntity, string>> selector,
        CancellationToken cancellationToken) =>
        MaxAsync(selector, new Query<TEntity>(), cancellationToken);

    private IQueryable<TEntity> CreateQueryable()
    {
        var session = transactionManager.Session;
        return session is null
            ? Collection.AsQueryable()
            : Collection.AsQueryable(session);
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

    private static readonly Lazy<LambdaExpression[]> IdSelectors = new(() =>
    {
        var id = global::MongoDB.Bson.Serialization.BsonClassMap.LookupClassMap(typeof(TEntity)).IdMemberMap;
        if (id is null)
            return [];
        var row = Expression.Parameter(typeof(TEntity), "row");
        return [Expression.Lambda(Expression.MakeMemberAccess(row, id.MemberInfo), row)];
    });

    private static LambdaExpression[] KeySelectors(bool required = true)
    {
        var keys = IdSelectors.Value;
        if (required && keys.Length == 0)
            throw new NotSupportedException("Paged MongoDB queries require a mapped _id.");
        return keys;
    }

    private IQueryable<TEntity> CreateQuery(IQuery<TEntity> query) =>
        MongoQuerySemantics.Normalize(StablePage(query).ApplyQuery(CreateQueryable()));

    private IQueryable<TEntity> CreateCountQuery(Expression<Func<TEntity, bool>>? predicate) =>
        MongoQuerySemantics.Normalize(QueryState<TEntity>.ApplyOrdered(CreateQueryable(), predicate, []));

    private IQueryable<TResult> CreateQuery<TResult>(IQuery<TEntity, TResult> query)
    {
        if (query.Selector is null)
        {
            throw new ArgumentNullException(nameof(query.Selector));
        }

        return MongoQuerySemantics.Normalize(StablePage(query).ApplyQuery(CreateQueryable()));
    }

    private static bool IsCustomQuery(IQuery<TEntity> query) =>
        !QueryExecutionExtensions.UsesDefaultApplication<IQuery<TEntity>, Query<TEntity>>(query);

    private static bool IsCustomQuery<TResult>(IQuery<TEntity, TResult> query) =>
        !QueryExecutionExtensions.UsesDefaultApplication<IQuery<TEntity, TResult>, Query<TEntity, TResult>>(query);

    private async ValueTask<T?> AggregateAsync<T>(
        Expression<Func<TEntity, T>> selector,
        IQuery<TEntity> specQuery,
        bool minimum,
        CancellationToken cancellationToken)
        where T : struct
    {
        ArgumentNullException.ThrowIfNull(selector);
        ArgumentNullException.ThrowIfNull(specQuery);
        var query = CreateQuery(specQuery).Select(MongoQuerySemantics.Normalize(selector));
        if (!await query.AnyAsync(cancellationToken))
        {
            return null;
        }

        return minimum
            ? await query.MinAsync(cancellationToken)
            : await query.MaxAsync(cancellationToken);
    }

    private async ValueTask<string?> AggregateAsync(
        Expression<Func<TEntity, string>> selector,
        IQuery<TEntity> specQuery,
        bool minimum,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(selector);
        ArgumentNullException.ThrowIfNull(specQuery);
        var query = CreateQuery(specQuery).Select(MongoQuerySemantics.Normalize(selector));
        if (!await query.AnyAsync(cancellationToken))
        {
            return null;
        }

        return minimum
            ? await query.MinAsync(cancellationToken)
            : await query.MaxAsync(cancellationToken);
    }
}
