using Microsoft.EntityFrameworkCore;

namespace RepoStack.EntityFrameworkCore;

/// <summary>
/// Manages transactions for a single EF Core context.
/// </summary>
/// <param name="dbContext">
/// The context shared by providers, repositories and the transaction manager in this scope.
/// </param>
public class TransactionManager(DbContext dbContext) : ITransactionManager
{
    /// <summary>
    /// Gets whether the context currently has an active transaction.
    /// </summary>
    public virtual bool IsTransactionStarted => dbContext.Database.CurrentTransaction != null;

    /// <summary>
    /// Begins a transaction if the context has no active transaction.
    /// </summary>
    /// <inheritdoc/>
    public virtual ValueTask BeginTransactionIfNotExistsAsync(CancellationToken cancellationToken)
    {
        return ContextExecution.RunAsync(dbContext, async () =>
            {
                if (!IsTransactionStarted)
                {
                    await dbContext.Database.BeginTransactionAsync(cancellationToken);
                }
            });
    }

    /// <summary>
    /// Commits the active transaction unless a previous operation invalidated this context.
    /// </summary>
    /// <inheritdoc/>
    public virtual ValueTask CommitTransactionIfExistsAsync(CancellationToken cancellationToken)
    {
        return ContextExecution.RunAsync(dbContext, async () =>
            {
                if (dbContext.Database.CurrentTransaction is { } transaction)
                {
                    await transaction.CommitAsync(cancellationToken);
                }
            });
    }

    /// <summary>
    /// Rolls back the active transaction and clears tracking, including during failure cleanup.
    /// </summary>
    /// <inheritdoc/>
    public virtual async ValueTask RollbackTransactionIfExistsAsync()
    {
        if (dbContext.Database.CurrentTransaction is { } transaction)
        {
            try
            {
                await transaction.RollbackAsync(CancellationToken.None);
            }
            catch (Exception error)
            {
                ContextExecution.MarkFailed(dbContext, error);
                throw;
            }
            finally
            {
                dbContext.ChangeTracker.Clear();
            }
        }
    }
}
