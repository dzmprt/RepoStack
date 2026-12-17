using System.Linq.Expressions;

namespace RepoStack;

/// <summary>
/// Represents a filtered, ordered, and paged entity query.
/// </summary>
/// <typeparam name="TEntity">
/// The entity type.
/// </typeparam>
public class Query<TEntity> : IQuery<TEntity>
{
    /// <summary>
    /// Gets the filter expression.
    /// </summary>
    public Expression<Func<TEntity, bool>>? Predicate { get; }

    /// <summary>
    /// Gets the maximum number of results, if specified.
    /// </summary>
    public int? Limit { get; }

    /// <summary>
    /// Gets the number of results to skip, if specified.
    /// </summary>
    public int? Offset { get; }

    /// <summary>
    /// Gets the query sort criteria.
    /// </summary>
    public IReadOnlyList<IQueryOrder<TEntity>> Orderings { get; }

    /// <summary>
    /// Initializes an entity query.
    /// </summary>
    /// <param name="predicate">
    /// The filter expression.
    /// </param>
    /// <param name="orderings">
    /// The sort criteria.
    /// </param>
    /// <param name="limit">
    /// The maximum number of results.
    /// </param>
    /// <param name="offset">
    /// The number of results to skip.
    /// </param>
    public Query(Expression<Func<TEntity, bool>>? predicate = null,
        IEnumerable<IQueryOrder<TEntity>>? orderings = null,
        int? limit = null, int? offset = null)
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
            {
                throw new ArgumentNullException(nameof(orderings), "Orderings cannot contain null elements.");
            }
        }
        Orderings = Array.AsReadOnly(snapshot);
    }
}

/// <summary>
/// Represents a filtered, ordered, and paged query with a projection.
/// </summary>
/// <typeparam name="TEntity">
/// The entity type.
/// </typeparam>
/// <typeparam name="TResult">
/// The projected result type.
/// </typeparam>
public class Query<TEntity, TResult> : IQuery<TEntity, TResult>
{
    private readonly Query<TEntity> sourceQuery;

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
    /// <param name="predicate">
    /// The filter expression.
    /// </param>
    /// <param name="selector">
    /// The projection expression.
    /// </param>
    /// <param name="orderings">
    /// The sort criteria.
    /// </param>
    /// <param name="limit">
    /// The maximum number of results.
    /// </param>
    /// <param name="offset">
    /// The number of results to skip.
    /// </param>
    public Query(Expression<Func<TEntity, bool>>? predicate, Expression<Func<TEntity, TResult>> selector,
        IEnumerable<IQueryOrder<TEntity>>? orderings = null,
        int? limit = null, int? offset = null)
    {
        ArgumentNullException.ThrowIfNull(selector, nameof(selector));
        Selector = selector;
        sourceQuery = new Query<TEntity>(predicate, orderings, limit, offset);
    }
}
