using System.Linq.Expressions;

namespace RepoStack;

/// <summary>
/// Represents a filtered, ordered, and paged entity query.
/// </summary>
/// <typeparam name="TEntity">The entity type.</typeparam>
public class Query<TEntity> : IQuery<TEntity>
{
    private readonly QueryState<TEntity> state;

    /// <summary>
    /// Gets the filter expression.
    /// </summary>
    public Expression<Func<TEntity, bool>>? Predicate => state.Predicate;

    /// <summary>
    /// Gets the maximum number of results, if specified.
    /// </summary>
    public int? Limit => state.Limit;

    /// <summary>
    /// Gets the number of results to skip, if specified.
    /// </summary>
    public int? Offset => state.Offset;

    /// <summary>
    /// Gets the query sort criteria.
    /// </summary>
    public IReadOnlyList<IQueryOrder<TEntity>> Orderings => state.Orderings;

    /// <summary>
    /// Initializes an entity query.
    /// </summary>
    /// <param name="predicate">The filter expression.</param>
    /// <param name="orderings">The sort criteria.</param>
    /// <param name="limit">The maximum number of results.</param>
    /// <param name="offset">The number of results to skip.</param>
    public Query(Expression<Func<TEntity, bool>>? predicate = null,
            IEnumerable<IQueryOrder<TEntity>>? orderings = null,
            int? limit = null, int? offset = null)
    {
        state = new QueryState<TEntity>(predicate, orderings, limit, offset);
    }

    /// <summary>
    /// Applies this query to an entity source.
    /// </summary>
    /// <param name="source">The source to query.</param>
    /// <returns>The filtered query.</returns>
    public IQueryable<TEntity> ApplyQuery(IQueryable<TEntity> source) => state.ApplyQuery(source);
}

/// <summary>
/// Represents a filtered, ordered, and paged query with a projection.
/// </summary>
/// <typeparam name="TEntity">The entity type.</typeparam>
/// <typeparam name="TResult">The projected result type.</typeparam>
public class Query<TEntity, TResult> : IQuery<TEntity, TResult>
{
    private readonly QueryState<TEntity> sourceQuery;

    /// <summary>
    /// Gets the filter expression.
    /// </summary>
    public Expression<Func<TEntity, bool>>? Predicate => sourceQuery.Predicate;
    /// <summary>
    /// Gets the projection expression.
    /// </summary>
    public Expression<Func<TEntity, TResult>> Selector { get; }
    /// <summary>
    /// Gets the maximum number of results, if specified.
    /// </summary>
    public int? Limit => sourceQuery.Limit;

    /// <summary>
    /// Gets the number of results to skip, if specified.
    /// </summary>
    public int? Offset => sourceQuery.Offset;
    /// <summary>
    /// Gets the query sort criteria.
    /// </summary>
    public IReadOnlyList<IQueryOrder<TEntity>> Orderings => sourceQuery.Orderings;

    /// <summary>
    /// Initializes a projected query.
    /// </summary>
    /// <param name="predicate">The filter expression.</param>
    /// <param name="selector">The projection expression.</param>
    /// <param name="orderings">The sort criteria.</param>
    /// <param name="limit">The maximum number of results.</param>
    /// <param name="offset">The number of results to skip.</param>
    public Query(Expression<Func<TEntity, bool>>? predicate, Expression<Func<TEntity, TResult>> selector,
        IEnumerable<IQueryOrder<TEntity>>? orderings = null,
        int? limit = null, int? offset = null)
    {
        ArgumentNullException.ThrowIfNull(selector, nameof(selector));
        Selector = selector;
        sourceQuery = new QueryState<TEntity>(predicate, orderings, limit, offset);
    }

    /// <summary>
    /// Applies this query to an entity source.
    /// </summary>
    /// <param name="source">The source to query.</param>
    /// <returns>The projected query.</returns>
    public IQueryable<TResult> ApplyQuery(IQueryable<TEntity> source)
    {
        return sourceQuery.ApplyQuery(source).Select(Selector);
    }
}

internal readonly struct QueryState<TEntity>
{
    public Expression<Func<TEntity, bool>>? Predicate { get; }

    public int? Limit { get; }

    public int? Offset { get; }

    public IReadOnlyList<IQueryOrder<TEntity>> Orderings { get; }

    internal QueryState(Expression<Func<TEntity, bool>>? predicate,
        IEnumerable<IQueryOrder<TEntity>>? orderings, int? limit, int? offset)
    {
        if (limit.HasValue && limit.Value < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(limit));
        }
        if (offset.HasValue && offset.Value < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(offset));
        }
        Predicate = predicate;
        Limit = limit;
        Offset = offset;
        var snapshot = orderings?.ToArray();
        if (snapshot is null || snapshot.Length == 0)
        {
            Orderings = [];
            return;
        }
        foreach (var ordering in snapshot)
        {
            if (ordering is null)
                throw new ArgumentNullException(nameof(orderings), "Orderings cannot contain null elements.");
        }
        Orderings = Array.AsReadOnly(snapshot);
    }

    public IQueryable<TEntity> ApplyQuery(IQueryable<TEntity> source)
    {
        var ordered = ApplyOrdered(source, Predicate, Orderings);

        if (Offset.HasValue)
        {
            ordered = ordered.Skip(Offset.Value);
        }

        if (Limit.HasValue)
        {
            ordered = ordered.Take(Limit.Value);
        }

        return ordered;
    }

    internal static IQueryable<TEntity> ApplyOrdered(IQueryable<TEntity> source,
        Expression<Func<TEntity, bool>>? predicate, IReadOnlyList<IQueryOrder<TEntity>> orderings)
    {
        ArgumentNullException.ThrowIfNull(source, nameof(source));
        var filtered = predicate == null ? source : source.Where(predicate);

        IQueryable<TEntity> ordered = filtered;
        if (orderings.Count > 0)
        {
            var orderedQuery = orderings[0].Apply(filtered);
            for (var index = 1; index < orderings.Count; index++)
            {
                orderedQuery = orderings[index].ApplyThen(orderedQuery);
            }

            ordered = orderedQuery;
        }

        return ordered;
    }
}
