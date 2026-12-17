using System.Linq.Expressions;

namespace RepoStack;

/// <summary>
/// Defines read and write operations for an entity source.
/// </summary>
/// <typeparam name="TEntity">
/// The entity type.
/// </typeparam>
/// <remarks>
/// Writes participate in the current transaction. If you start a transaction explicitly or enable
/// automatic transaction startup, use <see cref="ITransactionManager"/> to commit or roll it back.
/// EF Core invalidates the context for further RepoStack operations after an operation fails.
/// Start a fresh scope before retrying.
/// </remarks>
public interface IRepository<TEntity> : IProvider<TEntity> where TEntity : class
{
    /// <summary>
    /// Inserts a new entity.
    /// </summary>
    /// <param name="entity">
    /// The entity to insert.
    /// </param>
    /// <param name="cancellationToken">
    /// A token that can cancel the operation.
    /// </param>
    /// <returns>
    /// A task that completes when the provider finishes the insert.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="entity"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="OperationCanceledException">
    /// The operation was canceled.
    /// </exception>
    ValueTask AddAsync(TEntity entity, CancellationToken cancellationToken);

    /// <summary>
    /// Inserts an entity only when the condition holds for the existing rows.
    /// </summary>
    /// <param name="entity">The new entity.</param>
    /// <param name="condition">A database query such as rows => rows.All(row => row.Name != name).</param>
    /// <param name="cancellationToken">A token that can cancel the operation.</param>
    /// <returns>True if inserted, false if the condition was not met.</returns>
    /// <remarks>An existing transaction must use serializable isolation.</remarks>
    ValueTask<bool> AddAsync(TEntity entity, Expression<Func<IQueryable<TEntity>, bool>> condition,
        CancellationToken cancellationToken);

    /// <summary>
    /// Inserts a batch of new entities.
    /// </summary>
    /// <param name="entities">
    /// A nonempty array of entities to insert.
    /// </param>
    /// <param name="cancellationToken">
    /// A token that can cancel the operation.
    /// </param>
    /// <returns>
    /// A task that completes when the provider finishes all inserts.
    /// </returns>
    /// <remarks>
    /// If an insert fails, no inserts from this batch are committed.
    /// </remarks>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="entities"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="entities"/> is empty or contains a <see langword="null"/> element.
    /// </exception>
    /// <exception cref="OperationCanceledException">
    /// The operation was canceled.
    /// </exception>
    ValueTask AddManyAsync(TEntity[] entities, CancellationToken cancellationToken);

    /// <summary>
    /// Deletes the only entity matching the query.
    /// </summary>
    /// <param name="query">
    /// A query with a required predicate that identifies the entity to delete.
    /// </param>
    /// <param name="cancellationToken">
    /// A token that can cancel the operation.
    /// </param>
    /// <returns>
    /// The number of entities deleted.
    /// </returns>
    /// <remarks>
    /// The uniqueness check ignores the query limit and offset. A limit of one cannot make multiple matches unique.
    /// </remarks>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="query"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// The selection contains no entities or more than one entity.
    /// </exception>
    /// <exception cref="OperationCanceledException">
    /// The operation was canceled.
    /// </exception>
    ValueTask<int> DeleteAsync(IQuery<TEntity> query, CancellationToken cancellationToken);

    /// <summary>
    /// Deletes the only entity matching the predicate.
    /// </summary>
    /// <param name="predicate">
    /// The required filter.
    /// </param>
    /// <param name="cancellationToken">
    /// A token that can cancel the operation.
    /// </param>
    /// <returns>
    /// The number of entities deleted.
    /// </returns>
    /// <exception cref="InvalidOperationException">
    /// The selection contains no entities or more than one entity.
    /// </exception>
    /// <exception cref="OperationCanceledException">
    /// The operation was canceled.
    /// </exception>
    ValueTask<int> DeleteAsync(Expression<Func<TEntity, bool>> predicate, CancellationToken cancellationToken);

    /// <summary>
    /// Deletes the entities selected by the query.
    /// </summary>
    /// <param name="query">
    /// A filtered or paged query that selects the entities to delete.
    /// </param>
    /// <param name="cancellationToken">
    /// A token that can cancel the operation.
    /// </param>
    /// <returns>
    /// The number of entities deleted, or zero if none matched.
    /// </returns>
    /// <remarks>
    /// Use DeleteAllAsync for an unfiltered, unpaged deletion.
    /// </remarks>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="query"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The limit is less than one or the offset is negative.
    /// </exception>
    /// <exception cref="OperationCanceledException">
    /// The operation was canceled.
    /// </exception>
    ValueTask<int> DeleteManyAsync(IQuery<TEntity> query, CancellationToken cancellationToken);

    /// <summary>
    /// Deletes all entities matching the predicate.
    /// </summary>
    /// <param name="predicate">
    /// The required filter.
    /// </param>
    /// <param name="cancellationToken">
    /// A token that can cancel the operation.
    /// </param>
    /// <returns>
    /// The number of entities deleted, or zero if none matched.
    /// </returns>
    /// <exception cref="OperationCanceledException">
    /// The operation was canceled.
    /// </exception>
    ValueTask<int> DeleteManyAsync(Expression<Func<TEntity, bool>> predicate, CancellationToken cancellationToken);

    /// <summary>
    /// Deletes all visible entities.
    /// </summary>
    /// <param name="cancellationToken">
    /// A token that can cancel the operation.
    /// </param>
    /// <returns>
    /// The number of rows deleted.
    /// </returns>
    ValueTask<int> DeleteAllAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Updates an existing tracked entity by key, including unchanged values.
    /// </summary>
    /// <param name="entity">
    /// The entity containing the key and the values to save.
    /// </param>
    /// <param name="cancellationToken">
    /// A token that can cancel the operation.
    /// </param>
    /// <returns>
    /// The number of entries written.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="entity"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// The entity is detached, has no key or cannot be updated in its current state.
    /// </exception>
    /// <exception cref="OperationCanceledException">
    /// The operation was canceled.
    /// </exception>
    ValueTask<int> UpdateAsync(TEntity entity, CancellationToken cancellationToken);

    /// <summary>
    /// Updates a batch of tracked entities only if every supplied key exists.
    /// </summary>
    /// <param name="entities">
    /// A nonempty array of entities containing the keys and values to save.
    /// </param>
    /// <param name="cancellationToken">
    /// A token that can cancel the operation.
    /// </param>
    /// <returns>
    /// The number of entries written.
    /// </returns>
    /// <remarks>
    /// If any key is missing, the repository saves none of the updates in this batch.
    /// </remarks>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="entities"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="entities"/> is empty, contains a <see langword="null"/> element or repeats an explicit key.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// An entity is detached, has no key or cannot be updated in its current state.
    /// </exception>
    /// <exception cref="OperationCanceledException">
    /// The operation was canceled.
    /// </exception>
    ValueTask<int> UpdateManyAsync(TEntity[] entities, CancellationToken cancellationToken);

    /// <summary>
    /// Writes all updatable properties of a tracked entity, including unchanged values.
    /// The same statement checks the key and the supplied condition against the stored row.
    /// </summary>
    /// <param name="entity">
    /// The tracked entity containing the changes.
    /// </param>
    /// <param name="optimisticLockCondition">
    /// The condition the stored row must satisfy at write time.
    /// </param>
    /// <param name="cancellationToken">
    /// A token that can cancel the operation.
    /// </param>
    /// <returns>
    /// The number of rows updated, including a matching row whose values were unchanged.
    /// </returns>
    /// <exception cref="OptimisticLockException{TEntity}">
    /// A write condition failed.
    /// </exception>
    ValueTask<int> UpdateAsync(
        TEntity entity,
        Expression<Func<TEntity, bool>> optimisticLockCondition,
        CancellationToken cancellationToken);

    /// <summary>
    /// Runs before the repository validates input, selects rows for deletion or changes entity state.
    /// </summary>
    /// <param name="entities">
    /// The unvalidated inputs for inserts and updates, which may contain null elements.
    /// Deletes and null batches supply an empty list.
    /// </param>
    /// <param name="cancellationToken">A token that can cancel the operation.</param>
    /// <returns>
    /// A task that completes when the hook finishes.
    /// </returns>
    ValueTask OnBeforeStateChangeAsync(IReadOnlyList<TEntity> entities, CancellationToken cancellationToken);

    /// <summary>
    /// Runs after a write operation completes successfully, even when it affects no rows.
    /// </summary>
    /// <param name="entities">The affected entities, or an empty list if no rows were affected.</param>
    /// <param name="cancellationToken">A token that can cancel the operation.</param>
    /// <returns>
    /// A task that completes when the hook finishes.
    /// </returns>
    ValueTask OnAfterStateChangeAsync(IReadOnlyList<TEntity> entities, CancellationToken cancellationToken);
}
