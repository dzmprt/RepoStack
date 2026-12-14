using MongoDB.Driver;

namespace RepoStack.MongoDB;

/// <summary>
/// Controls transactions on a scoped MongoDB client session.
/// </summary>
public sealed class MongoDBTransactionManager(IMongoClient client) : ITransactionManager, IDisposable
{
    internal IClientSessionHandle? Session { get; private set; }

    public bool IsTransactionStarted => Session?.IsInTransaction == true;

    public async ValueTask BeginTransactionIfNotExistsAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Session ??= await client.StartSessionAsync(cancellationToken: cancellationToken);
        if (!Session.IsInTransaction)
        {
            Session.StartTransaction();
        }
    }

    public async ValueTask CommitTransactionIfExistsAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (IsTransactionStarted)
        {
            await Session!.CommitTransactionAsync(cancellationToken);
        }
    }

    public async ValueTask RollbackTransactionIfExistsAsync()
    {
        if (IsTransactionStarted)
        {
            await Session!.AbortTransactionAsync();
        }
    }

    public void Dispose()
    {
        Session?.Dispose();
    }
}
