using System.Linq.Expressions;

namespace RepoStack;

/// <summary>
/// Defines read and write operations for an entity source.
/// </summary>
/// <typeparam name="TEntity">The entity type.</typeparam>
/// <remarks>
/// Writes participate in the current transaction. If you start a transaction explicitly or enable
/// automatic transaction startup, use <see cref="ITransactionManager"/> to commit or roll it back.
/// Standalone batches are atomic. A failed or canceled write rolls back the entire active
/// transaction, including earlier writes. Validation failures before writing leave an existing
/// transaction open.
/// </remarks>
public interface IRepository<TEntity> : IProvider<TEntity> where TEntity : class
{
    /// <summary>
    /// Inserts a new entity.
    /// </summary>
    /// <param name="entity">The entity to insert.</param>
    /// <param name="cancellationToken">A token that can cancel the operation.</param>
    /// <returns>A task that completes when the provider finishes the insert.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="entity"/> is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException">The operation was canceled.</exception>
    ValueTask AddAsync(TEntity entity, CancellationToken cancellationToken);

    /// <summary>
    /// Inserts a batch of new entities.
    /// </summary>
    /// <param name="entity">A nonempty array of entities to insert.</param>
    /// <param name="cancellationToken">A token that can cancel the operation.</param>
    /// <returns>A task that completes when the provider finishes all inserts.</returns>
    /// <remarks>
    /// If an insert fails, no inserts from this batch are committed.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="entity"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="entity"/> is empty or contains a <see langword="null"/> element.</exception>
    /// <exception cref="OperationCanceledException">The operation was canceled.</exception>
    ValueTask AddManyAsync(TEntity[] entity, CancellationToken cancellationToken);

    /// <summary>
    /// Deletes the only entity matching the query.
    /// </summary>
    /// <param name="specification">The query that identifies the entity to delete.</param>
    /// <param name="cancellationToken">A token that can cancel the operation.</param>
    /// <returns>The number of entities deleted.</returns>
    /// <remarks>
    /// The uniqueness check ignores the query limit and offset. A limit of one cannot make multiple matches unique.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="specification"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The selection contains no entities or more than one entity.</exception>
    /// <exception cref="OperationCanceledException">The operation was canceled.</exception>
    ValueTask<int> DeleteAsync(IQuery<TEntity> specification, CancellationToken cancellationToken);

    /// <summary>
    /// Deletes the only entity matching the predicate.
    /// </summary>
    /// <param name="predicate">The filter to apply, or <see langword="null"/> to consider all entities.</param>
    /// <param name="cancellationToken">A token that can cancel the operation.</param>
    /// <returns>The number of entities deleted.</returns>
    /// <remarks>
    /// With no filter, the source must contain exactly one entity.
    /// </remarks>
    /// <exception cref="InvalidOperationException">The selection contains no entities or more than one entity.</exception>
    /// <exception cref="OperationCanceledException">The operation was canceled.</exception>
    ValueTask<int> DeleteAsync(Expression<Func<TEntity, bool>>? predicate, CancellationToken cancellationToken);

    /// <summary>
    /// Deletes the entities selected by the query.
    /// </summary>
    /// <param name="specification">The query that selects the entities to delete, including any ordering and paging.</param>
    /// <param name="cancellationToken">A token that can cancel the operation.</param>
    /// <returns>The number of entities deleted, or zero if none matched.</returns>
    /// <remarks>
    /// An unfiltered query without paging selects all entities.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="specification"/> is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException">The operation was canceled.</exception>
    ValueTask<int> DeleteManyAsync(IQuery<TEntity> specification, CancellationToken cancellationToken);

    /// <summary>
    /// Deletes all entities matching the predicate.
    /// </summary>
    /// <param name="predicate">The filter to apply, or <see langword="null"/> to delete all entities.</param>
    /// <param name="cancellationToken">A token that can cancel the operation.</param>
    /// <returns>The number of entities deleted, or zero if none matched.</returns>
    /// <remarks>
    /// To delete every entity, call <c>DeleteManyAsync(predicate: null, cancellationToken: token)</c>.
    /// Naming the predicate distinguishes this overload from the query overload.
    /// </remarks>
    /// <exception cref="OperationCanceledException">The operation was canceled.</exception>
    ValueTask<int> DeleteManyAsync(Expression<Func<TEntity, bool>>? predicate, CancellationToken cancellationToken);

    /// <summary>
    /// Updates an existing entity by key.
    /// </summary>
    /// <param name="entity">The entity containing the key and the values to save.</param>
    /// <param name="cancellationToken">A token that can cancel the operation.</param>
    /// <returns>One if the entity changed, or zero if its values were unchanged.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="entity"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The key does not exist or the provider cannot resolve the update target.</exception>
    /// <exception cref="OperationCanceledException">The operation was canceled.</exception>
    ValueTask<int> UpdateAsync(TEntity entity, CancellationToken cancellationToken);

    /// <summary>
    /// Updates a batch of entities only if every supplied key exists.
    /// </summary>
    /// <param name="entities">A nonempty array of entities containing the keys and values to save.</param>
    /// <param name="cancellationToken">A token that can cancel the operation.</param>
    /// <returns>The number of entities whose values changed.</returns>
    /// <remarks>
    /// If any key is missing, the repository saves none of the updates in this batch.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="entities"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="entities"/> is empty, contains a <see langword="null"/> element or repeats an explicit key.</exception>
    /// <exception cref="InvalidOperationException">A key is missing or the provider cannot resolve an update target.</exception>
    /// <exception cref="OperationCanceledException">The operation was canceled.</exception>
    ValueTask<int> UpdateManyAsync(TEntity[] entities, CancellationToken cancellationToken);

    /// <summary>
    /// Updates the entity with the supplied key or inserts it if no match exists.
    /// </summary>
    /// <param name="entity">The entity to insert or update.</param>
    /// <param name="cancellationToken">A token that can cancel the operation.</param>
    /// <returns>One if the entity was inserted or changed, or zero if its values were unchanged.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="entity"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The provider cannot determine the entity key.</exception>
    /// <exception cref="OperationCanceledException">The operation was canceled.</exception>
    ValueTask<int> UpsertAsync(TEntity entity, CancellationToken cancellationToken);

    /// <summary>
    /// Inserts missing entities and updates existing entities by key.
    /// </summary>
    /// <param name="entities">A nonempty array of entities to insert or update.</param>
    /// <param name="cancellationToken">A token that can cancel the operation.</param>
    /// <returns>The number of entities inserted or changed.</returns>
    /// <remarks>
    /// If an insert or update fails, no changes from this batch are committed.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="entities"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="entities"/> is empty, contains a <see langword="null"/> element or repeats an explicit key.</exception>
    /// <exception cref="InvalidOperationException">The provider cannot determine the key of an entity in the batch.</exception>
    /// <exception cref="OperationCanceledException">The operation was canceled.</exception>
    ValueTask<int> UpsertManyAsync(TEntity[] entities, CancellationToken cancellationToken);
}
