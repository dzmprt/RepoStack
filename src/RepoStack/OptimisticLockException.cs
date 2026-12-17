namespace RepoStack;

/// <summary>
/// The stored row did not satisfy an optimistic write condition.
/// </summary>
/// <param name="message">
/// The description of the failed write condition.
/// </param>
public abstract class OptimisticLockException(string message) : Exception(message);

/// <summary>
/// The optimistic write condition failed for the specified entity type.
/// </summary>
/// <typeparam name="TEntity">
/// The entity type targeted by the conditional update.
/// </typeparam>
public class OptimisticLockException<TEntity>()
    : OptimisticLockException($"Optimistic lock conflict for {typeof(TEntity).Name}.");
