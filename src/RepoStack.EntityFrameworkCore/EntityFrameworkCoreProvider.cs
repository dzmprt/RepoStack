using System.Linq.Expressions;
using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore;

namespace RepoStack.EntityFrameworkCore;

/// <summary>
/// Executes entity and projection queries through EF Core without tracking results by default.
/// </summary>
/// <typeparam name="TEntity">
/// The mapped entity type.
/// </typeparam>
public class EntityFrameworkCoreProvider<TEntity> : IProvider<TEntity> where TEntity : class
{
    /// <summary>
    /// The context shared by providers, repositories and the transaction manager in this scope.
    /// </summary>
    protected DbContext DbContext { get; }

    /// <summary>
    /// The entity set used to construct queries.
    /// </summary>
    protected DbSet<TEntity> DbSet { get; }

    /// <summary>
    /// Indicates whether EF Core should leave query results detached.
    /// </summary>
    protected bool AsNoTracking { get; }

    /// <summary>
    /// Creates a provider that reads detached entities.
    /// </summary>
    /// <param name="dbContext">
    /// The context shared by providers, repositories and the transaction manager in this scope.
    /// </param>
    public EntityFrameworkCoreProvider(DbContext dbContext) : this(dbContext, true) { }

    /// <summary>
    /// Creates a provider with an explicit tracking mode.
    /// </summary>
    /// <param name="dbContext">
    /// The context shared by providers, repositories and the transaction manager in this scope.
    /// </param>
    /// <param name="useAsNoTracking">
    /// Set to <see langword="false"/> to track entities for repository updates.
    /// </param>
    protected EntityFrameworkCoreProvider(DbContext dbContext, bool useAsNoTracking)
    {
        DbContext = dbContext;
        DbSet = dbContext.Set<TEntity>();
        AsNoTracking = useAsNoTracking;
    }

    /// <summary>
    /// Gets the entity source with the configured tracking mode.
    /// </summary>
    protected virtual IQueryable<TEntity> Source => AsNoTracking ? DbSet.AsNoTracking() : DbSet.AsTracking();

    /// <summary>
    /// Applies the requested sort or orders by all primary key columns when a key is available.
    /// </summary>
    /// <param name="source">
    /// The query to order.
    /// </param>
    /// <param name="orderings">
    /// The explicit sort criteria, in priority order.
    /// </param>
    /// <returns>
    /// The ordered query, or the original source for a keyless type without explicit ordering.
    /// </returns>
    protected virtual IQueryable<TEntity> Order(IQueryable<TEntity> source, IReadOnlyList<IQueryOrder<TEntity>> orderings)
    {
        if (orderings.Count > 0)
        {
            return source.ApplyOrdering(orderings);
        }

        var key = DbSet.EntityType.FindPrimaryKey();
        if (key is null)
        {
            return source;
        }

        IOrderedQueryable<TEntity>? ordered = null;
        foreach (var property in key.Properties)
        {
            var name = property.Name;
            ordered = ordered is null
                ? source.OrderBy(row => EF.Property<object>(row, name))
                : ordered.ThenBy(row => EF.Property<object>(row, name));
        }
        return ordered!;
    }

    private static Expression<Func<TEntity, bool>>? Predicate(IQueryOptions<TEntity> query)
    {
        ArgumentNullException.ThrowIfNull(query);
        return query.Predicate;
    }

    /// <summary>
    /// Builds a filtered, ordered and paged query without executing it.
    /// </summary>
    /// <param name="query">
    /// The selection criteria.
    /// </param>
    /// <returns>
    /// The entity query ready for execution.
    /// </returns>
    protected virtual IQueryable<TEntity> BuildQuery(IQueryOptions<TEntity> query)
    {
        return Order(Source.ApplyFilter(query), query.Orderings).ApplyPaging(query.Offset, query.Limit);
    }

    /// <summary>
    /// Projects the selected page into the requested result type.
    /// </summary>
    /// <typeparam name="TResult">
    /// The projected result type.
    /// </typeparam>
    /// <param name="query">
    /// The selection criteria and projection.
    /// </param>
    /// <returns>
    /// The projected query ready for execution.
    /// </returns>
    protected virtual IQueryable<TResult> BuildProjectedQuery<TResult>(IQuery<TEntity, TResult> query)
    {
        return BuildQuery(query).Select(query.Selector);
    }

    private static readonly ConditionalWeakTable<TEntity, object> _providerResults = [];

    /// <summary>
    /// Checks whether a read-only provider returned this entity instance.
    /// </summary>
    /// <param name="entity">
    /// The instance to check.
    /// </param>
    /// <returns>
    /// <see langword="true"/> if the provider recorded the instance as a detached result.
    /// </returns>
    protected static bool IsProviderResult(TEntity entity)
    {
        return _providerResults.TryGetValue(entity, out _);
    }

    private async ValueTask<T> ReadAsync<T>(Func<ValueTask<T>> operation)
    {
        var result = await ContextExecution.RunAsync(DbContext, operation);
        if (AsNoTracking)
        {
            // Remember detached results without extending their lifetime, including across scopes.
            if (result is TEntity entity)
            {
                _providerResults.GetOrCreateValue(entity);
            }

            if (result is TEntity[] entities)
            {
                foreach (var item in entities)
                {
                    if (item is not null)
                    {
                        _providerResults.GetOrCreateValue(item);
                    }
                }
            }
        }
        return result;
    }

    /// <summary>
    /// Counts matching rows without applying ordering or paging.
    /// </summary>
    /// <inheritdoc/>
    public virtual ValueTask<long> CountAsync(
        IQuery<TEntity> query, CancellationToken cancellationToken)
    {
        return ReadAsync(() => new ValueTask<long>(
            Predicate(query) is { } predicate
                ? Source.LongCountAsync(predicate, cancellationToken)
                : Source.LongCountAsync(cancellationToken)));
    }

    /// <summary>
    /// Counts matching rows without applying ordering or paging.
    /// </summary>
    /// <inheritdoc/>
    public virtual ValueTask<long> CountAsync<TResult>(
        IQuery<TEntity, TResult> query, CancellationToken cancellationToken)
    {
        return ReadAsync(() => new ValueTask<long>(
            Predicate(query) is { } predicate
                ? Source.LongCountAsync(predicate, cancellationToken)
                : Source.LongCountAsync(cancellationToken)));
    }

    /// <summary>
    /// Returns the first match in the requested order, ignoring paging.
    /// </summary>
    /// <inheritdoc/>
    public virtual ValueTask<TEntity> FirstAsync(
        IQuery<TEntity> query, CancellationToken cancellationToken)
    {
        return ReadAsync(() =>
            {
                ArgumentNullException.ThrowIfNull(query);
                var ordered = Order(Source, query.Orderings);
                return new ValueTask<TEntity>(query.Predicate is { } predicate
                    ? ordered.FirstAsync(predicate, cancellationToken)
                    : ordered.FirstAsync(cancellationToken));
            });
    }

    /// <summary>
    /// Returns the first match in the requested order, ignoring paging.
    /// </summary>
    /// <inheritdoc/>
    public virtual ValueTask<TResult> FirstAsync<TResult>(
        IQuery<TEntity, TResult> query, CancellationToken cancellationToken)
    {
        return ReadAsync(() => new ValueTask<TResult>(
            Order(Source.ApplyFilter(query), query.Orderings).Select(query.Selector).FirstAsync(cancellationToken)));
    }

    /// <summary>
    /// Returns the first ordered match or the default value, ignoring paging.
    /// </summary>
    /// <inheritdoc/>
    public virtual ValueTask<TEntity?> FirstOrDefaultAsync(
        IQuery<TEntity> query, CancellationToken cancellationToken)
    {
        return ReadAsync(() =>
            {
                ArgumentNullException.ThrowIfNull(query);
                var ordered = Order(Source, query.Orderings);
                return new ValueTask<TEntity?>(query.Predicate is { } predicate
                    ? ordered.FirstOrDefaultAsync(predicate, cancellationToken)
                    : ordered.FirstOrDefaultAsync(cancellationToken));
            });
    }

    /// <summary>
    /// Returns the first ordered match or the default value, ignoring paging.
    /// </summary>
    /// <inheritdoc/>
    public virtual ValueTask<TResult?> FirstOrDefaultAsync<TResult>(
        IQuery<TEntity, TResult> query, CancellationToken cancellationToken)
    {
        return ReadAsync(() => new ValueTask<TResult?>(
            Order(Source.ApplyFilter(query), query.Orderings).Select(query.Selector).FirstOrDefaultAsync(cancellationToken)));
    }

    /// <summary>
    /// Returns the only match and checks uniqueness across all pages.
    /// </summary>
    /// <inheritdoc/>
    public virtual ValueTask<TEntity> SingleAsync(
        IQuery<TEntity> query, CancellationToken cancellationToken)
    {
        return ReadAsync(() => new ValueTask<TEntity>(
            Predicate(query) is { } predicate
                ? Source.SingleAsync(predicate, cancellationToken)
                : Source.SingleAsync(cancellationToken)));
    }

    /// <summary>
    /// Returns the only match and checks uniqueness across all pages.
    /// </summary>
    /// <inheritdoc/>
    public virtual ValueTask<TResult> SingleAsync<TResult>(
        IQuery<TEntity, TResult> query, CancellationToken cancellationToken)
    {
        return ReadAsync(() => new ValueTask<TResult>(
            Source.ApplyFilter(query).Select(query.Selector).SingleAsync(cancellationToken)));
    }

    /// <summary>
    /// Returns the only match or the default value, checking uniqueness across all pages.
    /// </summary>
    /// <inheritdoc/>
    public virtual ValueTask<TEntity?> SingleOrDefaultAsync(
        IQuery<TEntity> query, CancellationToken cancellationToken)
    {
        return ReadAsync(() => new ValueTask<TEntity?>(
            Predicate(query) is { } predicate
                ? Source.SingleOrDefaultAsync(predicate, cancellationToken)
                : Source.SingleOrDefaultAsync(cancellationToken)));
    }

    /// <summary>
    /// Returns the only match or the default value, checking uniqueness across all pages.
    /// </summary>
    /// <inheritdoc/>
    public virtual ValueTask<TResult?> SingleOrDefaultAsync<TResult>(
        IQuery<TEntity, TResult> query, CancellationToken cancellationToken)
    {
        return ReadAsync(() => new ValueTask<TResult?>(
            Source.ApplyFilter(query).Select(query.Selector).SingleOrDefaultAsync(cancellationToken)));
    }

    /// <summary>
    /// Materializes the requested page in query order.
    /// </summary>
    /// <inheritdoc/>
    public virtual ValueTask<TEntity[]> ToArrayAsync(
        IQuery<TEntity> query, CancellationToken cancellationToken)
    {
        return ReadAsync(() => new ValueTask<TEntity[]>(
            BuildQuery(query).ToArrayAsync(cancellationToken)));
    }

    /// <summary>
    /// Materializes the requested page in query order.
    /// </summary>
    /// <inheritdoc/>
    public virtual ValueTask<TResult[]> ToArrayAsync<TResult>(
        IQuery<TEntity, TResult> query, CancellationToken cancellationToken)
    {
        return ReadAsync(() => new ValueTask<TResult[]>(
            BuildProjectedQuery(query).ToArrayAsync(cancellationToken)));
    }

    /// <summary>
    /// Checks whether the selected page contains at least one row.
    /// </summary>
    /// <inheritdoc/>
    public virtual ValueTask<bool> AnyAsync(
        IQuery<TEntity> query, CancellationToken cancellationToken)
    {
        return ReadAsync(() => new ValueTask<bool>(
            BuildQuery(query).AnyAsync(cancellationToken)));
    }

    /// <summary>
    /// Checks whether the selected page contains at least one row.
    /// </summary>
    /// <inheritdoc/>
    public virtual ValueTask<bool> AnyAsync<TResult>(
        IQuery<TEntity, TResult> query, CancellationToken cancellationToken)
    {
        return ReadAsync(() => new ValueTask<bool>(
            BuildQuery(query).AnyAsync(cancellationToken)));
    }

    /// <summary>
    /// Selects distinct entities before applying ordering and paging.
    /// </summary>
    /// <inheritdoc/>
    public virtual ValueTask<TEntity[]> DistinctAsync(
        IQuery<TEntity> query, CancellationToken cancellationToken)
    {
        return ReadAsync(() => new ValueTask<TEntity[]>(
            Order(Source.ApplyFilter(query).Distinct(), query.Orderings)
                .ApplyPaging(query.Offset, query.Limit).ToArrayAsync(cancellationToken)));
    }

    /// <summary>
    /// Returns the largest selected value on the page or <see langword="null"/> for an empty page.
    /// </summary>
    /// <inheritdoc/>
    public virtual ValueTask<long?> MaxAsync(Expression<Func<TEntity, long>> selector,
        IQuery<TEntity> query, CancellationToken cancellationToken)
    {
        return ReadAsync(() => new ValueTask<long?>(
            BuildQuery(query).Select(selector).Select(value => (long?)value).MaxAsync(cancellationToken)));
    }

    /// <summary>
    /// Returns the largest selected value on the page or <see langword="null"/> for an empty page.
    /// </summary>
    /// <inheritdoc/>
    public virtual ValueTask<string?> MaxAsync(Expression<Func<TEntity, string>> selector,
        IQuery<TEntity> query, CancellationToken cancellationToken)
    {
        return ReadAsync(() => new ValueTask<string?>(
            BuildQuery(query).Select(selector).MaxAsync<string?>(cancellationToken)));
    }

    /// <summary>
    /// Returns the smallest selected value on the page or <see langword="null"/> for an empty page.
    /// </summary>
    /// <inheritdoc/>
    public virtual ValueTask<long?> MinAsync(Expression<Func<TEntity, long>> selector,
        IQuery<TEntity> query, CancellationToken cancellationToken)
    {
        return ReadAsync(() => new ValueTask<long?>(
            BuildQuery(query).Select(selector).Select(value => (long?)value).MinAsync(cancellationToken)));
    }

    /// <summary>
    /// Returns the smallest selected value on the page or <see langword="null"/> for an empty page.
    /// </summary>
    /// <inheritdoc/>
    public virtual ValueTask<string?> MinAsync(Expression<Func<TEntity, string>> selector,
        IQuery<TEntity> query, CancellationToken cancellationToken)
    {
        return ReadAsync(() => new ValueTask<string?>(
            BuildQuery(query).Select(selector).MinAsync<string?>(cancellationToken)));
    }

    /// <summary>
    /// Streams projected values in source order and applies .NET equality before paging.
    /// </summary>
    /// <inheritdoc/>
    public virtual ValueTask<TResult[]> DistinctAsync<TResult>(
        IQuery<TEntity, TResult> query, CancellationToken cancellationToken)
    {
        return ReadAsync(async () =>
            {
                // The sort key may be absent from the projection. Preserve the first occurrence
                // in source order without buffering the complete ordered input.
                var values = Order(Source.ApplyFilter(query), query.Orderings).Select(query.Selector);
                var seen = new HashSet<TResult>();
                var result = new List<TResult>();
                await foreach (var value in values.AsAsyncEnumerable().WithCancellation(cancellationToken))
                {
                    if (!seen.Add(value) || seen.Count <= (query.Offset ?? 0))
                    {
                        continue;
                    }

                    result.Add(value);
                    if (result.Count == query.Limit)
                    {
                        break;
                    }
                }
                return result.ToArray();
            });
    }
}
