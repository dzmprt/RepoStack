namespace RepoStack.SqlServer;

/// <summary>
/// Controls transactions on the scoped SQL Server connection.
/// </summary>
public sealed class SqlServerTransactionManager(SqlServerSession session) : ITransactionManager
{
    public bool IsTransactionStarted => session.IsTransactionStarted;

    public ValueTask BeginTransactionIfNotExistsAsync(CancellationToken cancellationToken) =>
        session.BeginTransactionAsync(cancellationToken);

    public ValueTask CommitTransactionIfExistsAsync(CancellationToken cancellationToken) =>
        session.CommitTransactionAsync(cancellationToken);

    public ValueTask RollbackTransactionIfExistsAsync() =>
        session.RollbackTransactionAsync();
}
