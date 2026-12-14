using System.Linq.Expressions;

namespace RepoStack;

/// <summary>
/// Defines read operations for an entity source.
/// </summary>
/// <typeparam name="TEntity">The entity type.</typeparam>
public interface IProvider<TEntity> where TEntity : class
{
    /// <summary>
    /// Returns projected results matching a query.
    /// </summary>
    /// <typeparam name="TResult">The projected result type.</typeparam>
    /// <param name="specQuery">The projected query.</param><param name="cancellationToken">The cancellation token.</param>
    /// <returns>All matching projected results.</returns>
    ValueTask<TResult[]> ToArrayAsync<TResult>(IQuery<TEntity, TResult> specQuery, CancellationToken cancellationToken);

    /// <summary>
    /// Returns entities matching a filter, ordering, and paging parameters.
    /// </summary>
    /// <param name="predicate">The optional filter expression.</param>
    /// <param name="orderings">The optional sort criteria.</param>
    /// <param name="limit">The optional maximum number of results.</param>
    /// <param name="offset">The optional number of results to skip.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>All matching entities.</returns>
    ValueTask<TEntity[]> ToArrayAsync(Expression<Func<TEntity, bool>>? predicate,
        IQueryOrder<TEntity>[]? orderings, int? limit, int? offset, CancellationToken cancellationToken) =>
        ToArrayAsync(new Query<TEntity>(predicate, orderings, limit, offset), cancellationToken);

    /// <summary>
    /// Returns entities matching a query.
    /// </summary>
    /// <param name="specQuery">The query.</param><param name="cancellationToken">The cancellation token.</param>
    /// <returns>All matching entities.</returns>
    ValueTask<TEntity[]> ToArrayAsync(IQuery<TEntity> specQuery, CancellationToken cancellationToken);

    /// <summary>
    /// Returns all entities.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>All entities.</returns>
    ValueTask<TEntity[]> ToArrayAsync(CancellationToken cancellationToken) =>
        ToArrayAsync(new Query<TEntity>(), cancellationToken);

    /// <summary>
    /// Returns distinct entities matching a query. Pagination is applied after distinct values are selected.
    /// </summary>
    ValueTask<TEntity[]> DistinctAsync(IQuery<TEntity> specQuery, CancellationToken cancellationToken);

    /// <summary>
    /// Returns distinct projected results matching a query. Pagination is applied after distinct values are selected.
    /// </summary>
    ValueTask<TResult[]> DistinctAsync<TResult>(
        IQuery<TEntity, TResult> specQuery,
        CancellationToken cancellationToken);

    /// <summary>
    /// Returns the first projected result or the default value.
    /// Query ordering and filtering are applied; limit and offset are ignored.
    /// </summary>
    /// <typeparam name="TResult">The projected result type.</typeparam>
    /// <param name="specQuery">The projected query.</param><param name="cancellationToken">The cancellation token.</param>
    /// <returns>The first matching result, or <see langword="null"/>.</returns>
    ValueTask<TResult?> FirstOrDefaultAsync<TResult>(IQuery<TEntity, TResult> specQuery, CancellationToken cancellationToken);

    /// <summary>
    /// Returns the first projected result.
    /// Query ordering and filtering are applied; limit and offset are ignored.
    /// </summary>
    ValueTask<TResult> FirstAsync<TResult>(IQuery<TEntity, TResult> specQuery, CancellationToken cancellationToken);

    /// <summary>
    /// Returns the first entity matching a filter, or the default value.
    /// </summary>
    /// <param name="predicate">The optional filter expression.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The first matching entity, or <see langword="null"/>.</returns>
    ValueTask<TEntity?> FirstOrDefaultAsync(Expression<Func<TEntity, bool>>? predicate, CancellationToken cancellationToken) =>
        FirstOrDefaultAsync(new Query<TEntity>(predicate), cancellationToken);

    /// <summary>
    /// Returns the first matching entity.
    /// </summary>
    /// <param name="predicate">The filter to apply, or <see langword="null"/> to consider all entities.</param>
    /// <param name="cancellationToken">A token that can cancel the operation.</param>
    /// <returns>The first matching entity.</returns>
    /// <exception cref="InvalidOperationException">No entity matches the selection.</exception>
    /// <exception cref="OperationCanceledException">The operation was canceled.</exception>
    ValueTask<TEntity> FirstAsync(Expression<Func<TEntity, bool>>? predicate, CancellationToken cancellationToken) =>
        FirstAsync(new Query<TEntity>(predicate), cancellationToken);

    /// <summary>
    /// Returns the first entity matching a filter and ordering, or the default value.
    /// </summary>
    /// <param name="predicate">The optional filter expression.</param>
    /// <param name="orderings">The optional sort criteria.</param>
    /// <param name="limit">Accepted for API consistency but ignored.</param>
    /// <param name="offset">Accepted for API consistency but ignored.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The first matching entity, or <see langword="null"/>.</returns>
    ValueTask<TEntity?> FirstOrDefaultAsync(Expression<Func<TEntity, bool>>? predicate,
        IQueryOrder<TEntity>[]? orderings, int? limit, int? offset, CancellationToken cancellationToken) =>
        FirstOrDefaultAsync(new Query<TEntity>(predicate, orderings), cancellationToken);

    /// <summary>
    /// Returns the first entity matching a filter and ordering.
    /// Limit and offset are accepted for API consistency but ignored.
    /// </summary>
    ValueTask<TEntity> FirstAsync(Expression<Func<TEntity, bool>>? predicate,
        IQueryOrder<TEntity>[]? orderings, int? limit, int? offset, CancellationToken cancellationToken) =>
        FirstAsync(new Query<TEntity>(predicate, orderings), cancellationToken);

    /// <summary>
    /// Returns the first matching entity or the default value.
    /// Query ordering and filtering are applied; limit and offset are ignored.
    /// </summary>
    /// <param name="specQuery">The query.</param><param name="cancellationToken">The cancellation token.</param>
    /// <returns>The first matching entity, or <see langword="null"/>.</returns>
    ValueTask<TEntity?> FirstOrDefaultAsync(IQuery<TEntity> specQuery, CancellationToken cancellationToken);

    /// <summary>
    /// Returns the first matching entity.
    /// Query ordering and filtering are applied; limit and offset are ignored.
    /// </summary>
    ValueTask<TEntity> FirstAsync(IQuery<TEntity> specQuery, CancellationToken cancellationToken);

    /// <summary>
    /// Returns the first entity or the default value.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The first entity, or <see langword="null"/>.</returns>
    ValueTask<TEntity?> FirstOrDefaultAsync(CancellationToken cancellationToken) =>
        FirstOrDefaultAsync(new Query<TEntity>(), cancellationToken);

    /// <summary>
    /// Returns the first entity in the source.
    /// </summary>
    /// <param name="cancellationToken">A token that can cancel the operation.</param>
    /// <returns>The first entity in the source.</returns>
    /// <exception cref="InvalidOperationException">No entity matches the selection.</exception>
    /// <exception cref="OperationCanceledException">The operation was canceled.</exception>
    ValueTask<TEntity> FirstAsync(CancellationToken cancellationToken) =>
        FirstAsync(new Query<TEntity>(), cancellationToken);

    /// <summary>
    /// Returns the only projected result or the default value.
    /// Query filtering is applied; limit and offset are ignored.
    /// </summary>
    /// <typeparam name="TResult">The projected result type.</typeparam>
    /// <param name="specQuery">The projected query.</param><param name="cancellationToken">The cancellation token.</param>
    /// <returns>The only matching result, or <see langword="null"/>.</returns>
    ValueTask<TResult?> SingleOrDefaultAsync<TResult>(IQuery<TEntity, TResult> specQuery, CancellationToken cancellationToken);

    /// <summary>
    /// Returns the only entity matching a filter, or the default value.
    /// </summary>
    /// <param name="predicate">The optional filter expression.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The only matching entity, or <see langword="null"/>.</returns>
    ValueTask<TEntity?> SingleOrDefaultAsync(Expression<Func<TEntity, bool>>? predicate, CancellationToken cancellationToken) =>
        SingleOrDefaultAsync(new Query<TEntity>(predicate), cancellationToken);

    /// <summary>
    /// Returns the only entity matching a filter, or the default value.
    /// </summary>
    /// <param name="predicate">The optional filter expression.</param>
    /// <param name="orderings">The optional sort criteria.</param>
    /// <param name="limit">Accepted for API consistency but ignored.</param>
    /// <param name="offset">Accepted for API consistency but ignored.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The only matching entity, or <see langword="null"/>.</returns>
    ValueTask<TEntity?> SingleOrDefaultAsync(Expression<Func<TEntity, bool>>? predicate,
        IQueryOrder<TEntity>[]? orderings, int? limit, int? offset, CancellationToken cancellationToken) =>
        SingleOrDefaultAsync(new Query<TEntity>(predicate, orderings), cancellationToken);

    /// <summary>
    /// Returns the only matching entity or the default value.
    /// Query filtering is applied; limit and offset are ignored.
    /// </summary>
    /// <param name="specQuery">The query.</param><param name="cancellationToken">The cancellation token.</param>
    /// <returns>The only matching entity, or <see langword="null"/>.</returns>
    ValueTask<TEntity?> SingleOrDefaultAsync(IQuery<TEntity> specQuery, CancellationToken cancellationToken);

    /// <summary>
    /// Returns the only entity or the default value.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The only entity, or <see langword="null"/>.</returns>
    ValueTask<TEntity?> SingleOrDefaultAsync(CancellationToken cancellationToken) =>
        SingleOrDefaultAsync(new Query<TEntity>(), cancellationToken);

    /// <summary>
    /// Returns the only matching entity value.
    /// Query filtering is applied; limit and offset are ignored.
    /// </summary>
    /// <typeparam name="TResult">The projected result type.</typeparam>
    /// <param name="specQuery">The query.</param><param name="cancellationToken">The cancellation token.</param>
    /// <returns>The only matching entity or throw exception.</returns>
    ValueTask<TResult> SingleAsync<TResult>(IQuery<TEntity, TResult> specQuery, CancellationToken cancellationToken);

    /// <summary>
    /// Returns the only entity matching a filter, or throws when the result count is not one.
    /// </summary>
    /// <param name="predicate">The optional filter expression.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The only matching entity.</returns>
    ValueTask<TEntity> SingleAsync(Expression<Func<TEntity, bool>>? predicate, CancellationToken cancellationToken) =>
        SingleAsync(new Query<TEntity>(predicate), cancellationToken);

    /// <summary>
    /// Returns the only matching entity value.
    /// Query filtering is applied; limit and offset are ignored.
    /// </summary>
    /// <param name="specQuery">The query.</param><param name="cancellationToken">The cancellation token.</param>
    /// <returns>The only matching entity or throw exception.</returns>
    ValueTask<TEntity> SingleAsync(IQuery<TEntity> specQuery, CancellationToken cancellationToken);

    /// <summary>
    /// Returns the only entity value.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The only matching entity or throw exception.</returns>
    ValueTask<TEntity> SingleAsync(CancellationToken cancellationToken) =>
        SingleAsync(new Query<TEntity>(), cancellationToken);

    /// <summary>
    /// Counts entities matching a query without applying ordering, offset, or limit.
    /// </summary>
    /// <param name="specQuery">The query.</param><param name="cancellationToken">The cancellation token.</param>
    /// <returns>The number of matching entities.</returns>
    ValueTask<long> CountAsync(IQuery<TEntity> specQuery, CancellationToken cancellationToken);

    /// <summary>
    /// Counts entities matching a filter without applying pagination.
    /// </summary>
    /// <param name="predicate">The optional filter expression.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The number of matching entities.</returns>
    ValueTask<long> CountAsync(Expression<Func<TEntity, bool>>? predicate, CancellationToken cancellationToken) =>
        CountAsync(new Query<TEntity>(predicate), cancellationToken);

    /// <summary>
    /// Counts entities.
    /// </summary>
    /// <returns>The number of entities.</returns>
    ValueTask<long> CountAsync(CancellationToken cancellationToken) =>
        CountAsync(new Query<TEntity>(), cancellationToken);

    /// <summary>
    /// Counts projected entities matching a query without applying ordering, offset, or limit.
    /// </summary>
    /// <typeparam name="TResult">The projected result type.</typeparam>
    /// <param name="specQuery">The query.</param><param name="cancellationToken">The cancellation token.</param>
    /// <returns>The number of matching entities.</returns>
    ValueTask<long> CountAsync<TResult>(IQuery<TEntity, TResult> specQuery, CancellationToken cancellationToken);

    /// <summary>
    /// Determines whether a query has any results.
    /// </summary>
    /// <param name="specQuery">The query.</param><param name="cancellationToken">The cancellation token.</param>
    /// <returns><see langword="true"/> when a result exists.</returns>
    ValueTask<bool> AnyAsync(IQuery<TEntity> specQuery, CancellationToken cancellationToken);

    /// <summary>
    /// Determines whether a filter has any matching entities.
    /// </summary>
    /// <param name="predicate">The optional filter expression.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see langword="true"/> when a matching entity exists.</returns>
    ValueTask<bool> AnyAsync(Expression<Func<TEntity, bool>>? predicate, CancellationToken cancellationToken) =>
        AnyAsync(new Query<TEntity>(predicate), cancellationToken);

    /// <summary>
    /// Determines whether a projected query has any results.
    /// </summary>
    /// <typeparam name="TResult">The projected result type.</typeparam>
    /// <param name="specQuery">The projected query.</param><param name="cancellationToken">The cancellation token.</param>
    /// <returns><see langword="true"/> when a result exists.</returns>
    ValueTask<bool> AnyAsync<TResult>(IQuery<TEntity, TResult> specQuery, CancellationToken cancellationToken);

    /// <summary>
    /// Determines whether any entity exists.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see langword="true"/> when an entity exists.</returns>
    ValueTask<bool> AnyAsync(CancellationToken cancellationToken) =>
        AnyAsync(new Query<TEntity>(), cancellationToken);

    /// <summary>
    /// Computes the minimum value across entities matching the query.
    /// </summary>
    /// <param name="selector">The expression that selects the value to compare.</param>
    /// <param name="specQuery">The query that selects the entities to evaluate.</param>
    /// <param name="cancellationToken">A token that can cancel the operation.</param>
    /// <returns>The minimum value, or <see langword="null"/> if there are no values.</returns>
    /// <exception cref="OperationCanceledException">The operation was canceled.</exception>
    ValueTask<long?> MinAsync(
        Expression<Func<TEntity, long>> selector,
        IQuery<TEntity> specQuery,
        CancellationToken cancellationToken);

    /// <summary>
    /// Computes the minimum value across all entities.
    /// </summary>
    /// <param name="selector">The expression that selects the value to compare.</param>
    /// <param name="cancellationToken">A token that can cancel the operation.</param>
    /// <returns>The minimum value, or <see langword="null"/> if there are no values.</returns>
    /// <exception cref="OperationCanceledException">The operation was canceled.</exception>
    ValueTask<long?> MinAsync(
        Expression<Func<TEntity, long>> selector,
        CancellationToken cancellationToken) =>
        MinAsync(selector, new Query<TEntity>(), cancellationToken);

    /// <summary>
    /// Computes the minimum value across entities matching the query.
    /// </summary>
    /// <param name="selector">The expression that selects the value to compare.</param>
    /// <param name="specQuery">The query that selects the entities to evaluate.</param>
    /// <param name="cancellationToken">A token that can cancel the operation.</param>
    /// <returns>The minimum value, or <see langword="null"/> if there are no values.</returns>
    /// <exception cref="OperationCanceledException">The operation was canceled.</exception>
    ValueTask<string?> MinAsync(
        Expression<Func<TEntity, string>> selector,
        IQuery<TEntity> specQuery,
        CancellationToken cancellationToken);

    /// <summary>
    /// Computes the minimum value across all entities.
    /// </summary>
    /// <param name="selector">The expression that selects the value to compare.</param>
    /// <param name="cancellationToken">A token that can cancel the operation.</param>
    /// <returns>The minimum value, or <see langword="null"/> if there are no values.</returns>
    /// <exception cref="OperationCanceledException">The operation was canceled.</exception>
    ValueTask<string?> MinAsync(
        Expression<Func<TEntity, string>> selector,
        CancellationToken cancellationToken) =>
        MinAsync(selector, new Query<TEntity>(), cancellationToken);

    /// <summary>
    /// Computes the maximum value across entities matching the query.
    /// </summary>
    /// <param name="selector">The expression that selects the value to compare.</param>
    /// <param name="specQuery">The query that selects the entities to evaluate.</param>
    /// <param name="cancellationToken">A token that can cancel the operation.</param>
    /// <returns>The maximum value, or <see langword="null"/> if there are no values.</returns>
    /// <exception cref="OperationCanceledException">The operation was canceled.</exception>
    ValueTask<long?> MaxAsync(
        Expression<Func<TEntity, long>> selector,
        IQuery<TEntity> specQuery,
        CancellationToken cancellationToken);

    /// <summary>
    /// Computes the maximum value across all entities.
    /// </summary>
    /// <param name="selector">The expression that selects the value to compare.</param>
    /// <param name="cancellationToken">A token that can cancel the operation.</param>
    /// <returns>The maximum value, or <see langword="null"/> if there are no values.</returns>
    /// <exception cref="OperationCanceledException">The operation was canceled.</exception>
    ValueTask<long?> MaxAsync(
        Expression<Func<TEntity, long>> selector,
        CancellationToken cancellationToken) =>
        MaxAsync(selector, new Query<TEntity>(), cancellationToken);

    /// <summary>
    /// Computes the maximum value across entities matching the query.
    /// </summary>
    /// <param name="selector">The expression that selects the value to compare.</param>
    /// <param name="specQuery">The query that selects the entities to evaluate.</param>
    /// <param name="cancellationToken">A token that can cancel the operation.</param>
    /// <returns>The maximum value, or <see langword="null"/> if there are no values.</returns>
    /// <exception cref="OperationCanceledException">The operation was canceled.</exception>
    ValueTask<string?> MaxAsync(
        Expression<Func<TEntity, string>> selector,
        IQuery<TEntity> specQuery,
        CancellationToken cancellationToken);

    /// <summary>
    /// Computes the maximum value across all entities.
    /// </summary>
    /// <param name="selector">The expression that selects the value to compare.</param>
    /// <param name="cancellationToken">A token that can cancel the operation.</param>
    /// <returns>The maximum value, or <see langword="null"/> if there are no values.</returns>
    /// <exception cref="OperationCanceledException">The operation was canceled.</exception>
    ValueTask<string?> MaxAsync(
        Expression<Func<TEntity, string>> selector,
        CancellationToken cancellationToken) =>
        MaxAsync(selector, new Query<TEntity>(), cancellationToken);
}