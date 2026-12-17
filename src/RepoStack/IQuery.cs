using System.Linq.Expressions;

namespace RepoStack;

/// <summary>
/// Filtering, ordering and paging shared by both query shapes.
/// </summary>
/// <typeparam name="TEntity">
/// The type of entity to query.
/// </typeparam>
public interface IQueryOptions<TEntity>
{
    /// <summary>
    /// Gets the filter expression.
    /// </summary>
    Expression<Func<TEntity, bool>>? Predicate { get; }

    /// <summary>
    /// Gets the maximum number of results, if specified.
    /// </summary>
    int? Limit { get; }

    /// <summary>
    /// Gets the number of results to skip, if specified.
    /// </summary>
    int? Offset { get; }

    /// <summary>
    /// Gets the query sort criteria.
    /// </summary>
    IReadOnlyList<IQueryOrder<TEntity>> Orderings { get; }
}

/// <summary>
/// Describes a query returning entities.
/// </summary>
/// <typeparam name="TEntity">
/// The type of entity to query.
/// </typeparam>
public interface IQuery<TEntity> : IQueryOptions<TEntity>;

/// <summary>
/// Describes a query returning projected values.
/// </summary>
/// <typeparam name="TEntity">
/// The type of entity to query.
/// </typeparam>
/// <typeparam name="TResult">
/// The projected result type.
/// </typeparam>
public interface IQuery<TEntity, TResult> : IQueryOptions<TEntity>
{
    /// <summary>
    /// Gets the projection expression.
    /// </summary>
    Expression<Func<TEntity, TResult>> Selector { get; }
}
