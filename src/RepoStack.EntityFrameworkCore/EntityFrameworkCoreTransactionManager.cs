using Microsoft.EntityFrameworkCore;

namespace RepoStack.EntityFrameworkCore;

public class EntityFrameworkCoreTransactionManager : ITransactionManager
{
    private readonly DbContext dbContext;

    public EntityFrameworkCoreTransactionManager(DbContext dbContext)
    {
        ArgumentNullException.ThrowIfNull(dbContext);
        this.dbContext = dbContext;
    }

    public bool IsTransactionStarted => dbContext.Database.CurrentTransaction != null;

    public async ValueTask BeginTransactionIfNotExistsAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (dbContext.Database.CurrentTransaction == null)
        {
            await dbContext.Database.BeginTransactionAsync(cancellationToken);
        }
    }

    public async ValueTask CommitTransactionIfExistsAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (dbContext.Database.CurrentTransaction != null)
        {
            await dbContext.Database.CommitTransactionAsync(cancellationToken);
        }
    }

    public async ValueTask RollbackTransactionIfExistsAsync()
    {
        if (dbContext.Database.CurrentTransaction != null)
        {
            await dbContext.Database.RollbackTransactionAsync();
            dbContext.ChangeTracker.Clear();
        }
    }
}