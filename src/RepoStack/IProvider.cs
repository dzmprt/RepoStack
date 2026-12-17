using System.Linq.Expressions;

namespace RepoStack;

/// <summary>
/// Defines read operations for an entity source.
/// </summary>
/// <typeparam name="TEntity">
/// The entity type.
/// </typeparam>
public interface IProvider<TEntity> where TEntity : class
{
    /// <summary>
    /// Determines whether a query has any results.
    /// </summary>
    /// <param name="query">
    /// The query.
    /// </param>
    /// <param name="cancellationToken">
    /// The cancellation token.
    /// </param>
    /// <returns>
    /// <see langword="true"/> when a result exists.
    /// </returns>
    ValueTask<bool> AnyAsync(
        IQuery<TEntity> query,
        CancellationToken cancellationToken);

    /// <summary>
    /// Determines whether a projected query has any results.
    /// </summary>
    /// <typeparam name="TResult">
    /// The projected result type.
    /// </typeparam>
    /// <param name="query">
    /// The projected query.
    /// </param>
    /// <param name="cancellationToken">
    /// The cancellation token.
    /// </param>
    /// <returns>
    /// <see langword="true"/> when a result exists.
    /// </returns>
    ValueTask<bool> AnyAsync<TResult>(
        IQuery<TEntity, TResult> query,
        CancellationToken cancellationToken);

    /// <summary>
    /// Counts entities matching a query without applying ordering, offset, or limit.
    /// </summary>
    /// <param name="query">
    /// The query.
    /// </param>
    /// <param name="cancellationToken">
    /// The cancellation token.
    /// </param>
    /// <returns>
    /// The number of matching entities.
    /// </returns>
    ValueTask<long> CountAsync(
        IQuery<TEntity> query,
        CancellationToken cancellationToken);

    /// <summary>
    /// Counts projected entities matching a query without applying ordering, offset, or limit.
    /// </summary>
    /// <typeparam name="TResult">
    /// The projected result type.
    /// </typeparam>
    /// <param name="query">
    /// The query.
    /// </param>
    /// <param name="cancellationToken">
    /// The cancellation token.
    /// </param>
    /// <returns>
    /// The number of matching entities.
    /// </returns>
    ValueTask<long> CountAsync<TResult>(
        IQuery<TEntity, TResult> query,
        CancellationToken cancellationToken);

    /// <summary>
    /// Returns distinct entities matching a query. Pagination is applied after distinct values are selected.
    /// </summary>
    /// <param name="query">
    /// The filter, ordering and paging options.
    /// </param>
    /// <param name="cancellationToken">
    /// A token that can cancel the operation.
    /// </param>
    /// <returns>
    /// The unique results in the requested page.
    /// </returns>
    ValueTask<TEntity[]> DistinctAsync(
        IQuery<TEntity> query,
        CancellationToken cancellationToken);

    /// <summary>
    /// Returns distinct projected results matching a query. Pagination is applied after distinct values are selected.
    /// </summary>
    /// <typeparam name="TResult">
    /// The projected result type.
    /// </typeparam>
    /// <param name="query">
    /// The filter, ordering and paging options.
    /// </param>
    /// <param name="cancellationToken">
    /// A token that can cancel the operation.
    /// </param>
    /// <returns>
    /// The unique results in the requested page.
    /// </returns>
    ValueTask<TResult[]> DistinctAsync<TResult>(
        IQuery<TEntity, TResult> query,
        CancellationToken cancellationToken);

    /// <summary>
    /// Returns the first matching entity.
    /// Ordering and filtering apply across all pages.
    /// </summary>
    /// <param name="query">
    /// The filter, ordering and paging options.
    /// </param>
    /// <param name="cancellationToken">
    /// A token that can cancel the operation.
    /// </param>
    /// <returns>
    /// The first matching result.
    /// </returns>
    /// <exception cref="InvalidOperationException">
    /// No row matches the filter.
    /// </exception>
    ValueTask<TEntity> FirstAsync(
        IQuery<TEntity> query,
        CancellationToken cancellationToken);

    /// <summary>
    /// Returns the first projected result.
    /// Ordering and filtering apply across all pages.
    /// </summary>
    /// <typeparam name="TResult">
    /// The projected result type.
    /// </typeparam>
    /// <param name="query">
    /// The filter, ordering and paging options.
    /// </param>
    /// <param name="cancellationToken">
    /// A token that can cancel the operation.
    /// </param>
    /// <returns>
    /// The first matching result.
    /// </returns>
    /// <exception cref="InvalidOperationException">
    /// No row matches the filter.
    /// </exception>
    ValueTask<TResult> FirstAsync<TResult>(
        IQuery<TEntity, TResult> query,
        CancellationToken cancellationToken);

    /// <summary>
    /// Returns the first matching entity or the default value.
    /// Ordering and filtering apply across all pages.
    /// </summary>
    /// <param name="query">
    /// The query.
    /// </param>
    /// <param name="cancellationToken">
    /// The cancellation token.
    /// </param>
    /// <returns>
    /// The first matching entity, or the default value.
    /// </returns>
    ValueTask<TEntity?> FirstOrDefaultAsync(
        IQuery<TEntity> query,
        CancellationToken cancellationToken);

    /// <summary>
    /// Returns the first projected result or the default value.
    /// Ordering and filtering apply across all pages.
    /// </summary>
    /// <typeparam name="TResult">
    /// The projected result type.
    /// </typeparam>
    /// <param name="query">
    /// The projected query.
    /// </param>
    /// <param name="cancellationToken">
    /// The cancellation token.
    /// </param>
    /// <returns>
    /// The first matching result, or the default value.
    /// </returns>
    ValueTask<TResult?> FirstOrDefaultAsync<TResult>(
        IQuery<TEntity, TResult> query,
        CancellationToken cancellationToken);

    /// <summary>
    /// Computes the maximum value across entities matching the query.
    /// </summary>
    /// <param name="selector">
    /// The expression that selects the value to compare.
    /// </param>
    /// <param name="query">
    /// The query that selects the entities to evaluate.
    /// </param>
    /// <param name="cancellationToken">
    /// A token that can cancel the operation.
    /// </param>
    /// <returns>
    /// The maximum value, or <see langword="null"/> if there are no values.
    /// </returns>
    /// <exception cref="OperationCanceledException">
    /// The operation was canceled.
    /// </exception>
    ValueTask<long?> MaxAsync(
        Expression<Func<TEntity, long>> selector,
        IQuery<TEntity> query,
        CancellationToken cancellationToken);

    /// <summary>
    /// Computes the maximum value across entities matching the query.
    /// </summary>
    /// <param name="selector">
    /// The expression that selects the value to compare.
    /// </param>
    /// <param name="query">
    /// The query that selects the entities to evaluate.
    /// </param>
    /// <param name="cancellationToken">
    /// A token that can cancel the operation.
    /// </param>
    /// <returns>
    /// The maximum value, or <see langword="null"/> if there are no values.
    /// </returns>
    /// <exception cref="OperationCanceledException">
    /// The operation was canceled.
    /// </exception>
    ValueTask<string?> MaxAsync(
        Expression<Func<TEntity, string>> selector,
        IQuery<TEntity> query,
        CancellationToken cancellationToken);

    /// <summary>
    /// Computes the minimum value across entities matching the query.
    /// </summary>
    /// <param name="selector">
    /// The expression that selects the value to compare.
    /// </param>
    /// <param name="query">
    /// The query that selects the entities to evaluate.
    /// </param>
    /// <param name="cancellationToken">
    /// A token that can cancel the operation.
    /// </param>
    /// <returns>
    /// The minimum value, or <see langword="null"/> if there are no values.
    /// </returns>
    /// <exception cref="OperationCanceledException">
    /// The operation was canceled.
    /// </exception>
    ValueTask<string?> MinAsync(
        Expression<Func<TEntity, string>> selector,
        IQuery<TEntity> query,
        CancellationToken cancellationToken);

    /// <summary>
    /// Computes the minimum value across entities matching the query.
    /// </summary>
    /// <param name="selector">
    /// The expression that selects the value to compare.
    /// </param>
    /// <param name="query">
    /// The query that selects the entities to evaluate.
    /// </param>
    /// <param name="cancellationToken">
    /// A token that can cancel the operation.
    /// </param>
    /// <returns>
    /// The minimum value, or <see langword="null"/> if there are no values.
    /// </returns>
    /// <exception cref="OperationCanceledException">
    /// The operation was canceled.
    /// </exception>
    ValueTask<long?> MinAsync(
        Expression<Func<TEntity, long>> selector,
        IQuery<TEntity> query,
        CancellationToken cancellationToken);

    /// <summary>
    /// Returns the only matching entity value.
    /// The uniqueness check includes every row matching the filter.
    /// </summary>
    /// <param name="query">
    /// The query.
    /// </param>
    /// <param name="cancellationToken">
    /// The cancellation token.
    /// </param>
    /// <returns>
    /// The only matching entity.
    /// </returns>
    /// <exception cref="InvalidOperationException">
    /// The filter matches zero rows or more than one row.
    /// </exception>
    ValueTask<TEntity> SingleAsync(
        IQuery<TEntity> query,
        CancellationToken cancellationToken);

    /// <summary>
    /// Returns the only matching entity value.
    /// The uniqueness check includes every row matching the filter.
    /// </summary>
    /// <typeparam name="TResult">
    /// The projected result type.
    /// </typeparam>
    /// <param name="query">
    /// The query.
    /// </param>
    /// <param name="cancellationToken">
    /// The cancellation token.
    /// </param>
    /// <returns>
    /// The only matching entity.
    /// </returns>
    /// <exception cref="InvalidOperationException">
    /// The filter matches zero rows or more than one row.
    /// </exception>
    ValueTask<TResult> SingleAsync<TResult>(
        IQuery<TEntity, TResult> query,
        CancellationToken cancellationToken);

    /// <summary>
    /// Returns the only matching entity or the default value.
    /// The uniqueness check includes every row matching the filter.
    /// </summary>
    /// <param name="query">
    /// The query.
    /// </param>
    /// <param name="cancellationToken">
    /// The cancellation token.
    /// </param>
    /// <returns>
    /// The only matching entity, or the default value.
    /// </returns>
    /// <exception cref="InvalidOperationException">
    /// More than one row matches the filter.
    /// </exception>
    ValueTask<TEntity?> SingleOrDefaultAsync(
        IQuery<TEntity> query,
        CancellationToken cancellationToken);

    /// <summary>
    /// Returns the only projected result or the default value.
    /// The uniqueness check includes every row matching the filter.
    /// </summary>
    /// <typeparam name="TResult">
    /// The projected result type.
    /// </typeparam>
    /// <param name="query">
    /// The projected query.
    /// </param>
    /// <param name="cancellationToken">
    /// The cancellation token.
    /// </param>
    /// <returns>
    /// The only matching result, or the default value.
    /// </returns>
    /// <exception cref="InvalidOperationException">
    /// More than one row matches the filter.
    /// </exception>
    ValueTask<TResult?> SingleOrDefaultAsync<TResult>(
        IQuery<TEntity, TResult> query,
        CancellationToken cancellationToken);

    /// <summary>
    /// Returns entities matching a query.
    /// </summary>
    /// <param name="query">
    /// The query.
    /// </param>
    /// <param name="cancellationToken">
    /// The cancellation token.
    /// </param>
    /// <returns>
    /// All matching entities.
    /// </returns>
    ValueTask<TEntity[]> ToArrayAsync(
        IQuery<TEntity> query,
        CancellationToken cancellationToken);

    /// <summary>
    /// Returns projected results matching a query.
    /// </summary>
    /// <typeparam name="TResult">
    /// The projected result type.
    /// </typeparam>
    /// <param name="query">
    /// The projected query.
    /// </param>
    /// <param name="cancellationToken">
    /// The cancellation token.
    /// </param>
    /// <returns>
    /// All matching projected results.
    /// </returns>
    ValueTask<TResult[]> ToArrayAsync<TResult>(
        IQuery<TEntity, TResult> query,
        CancellationToken cancellationToken);
}
