namespace RepoStack.PostgreSQL;

/// <summary>
/// Controls transactions on the scoped PostgreSQL connection.
/// </summary>
public sealed class PostgreSQLTransactionManager(PostgreSqlSession session) : ITransactionManager
{
    public bool IsTransactionStarted => session.IsTransactionStarted;

    public ValueTask BeginTransactionIfNotExistsAsync(CancellationToken cancellationToken) =>
        session.BeginTransactionAsync(cancellationToken);

    public ValueTask CommitTransactionIfExistsAsync(CancellationToken cancellationToken) =>
        session.CommitTransactionAsync(cancellationToken);

    public ValueTask RollbackTransactionIfExistsAsync() =>
        session.RollbackTransactionAsync();
}
