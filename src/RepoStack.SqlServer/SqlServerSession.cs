using Microsoft.Data.SqlClient;

namespace RepoStack.SqlServer;

/// <summary>
/// Owns the connection and transaction shared by RepoStack SQL Server services in one scope.
/// </summary>
public sealed class SqlServerSession(string connectionString) : IAsyncDisposable
{
    private readonly SemaphoreSlim connectionGate = new(1, 1);
    private readonly SemaphoreSlim operationGate = new(1, 1);
    private SqlConnection? connection;
    private SqlTransaction? transaction;

    public bool IsTransactionStarted => transaction is not null;

    public async ValueTask<SqlConnection> GetConnectionAsync(CancellationToken cancellationToken)
    {
        await connectionGate.WaitAsync(cancellationToken);
        try
        {
            if (connection is not null)
            {
                return connection;
            }

            var candidate = new SqlConnection(connectionString);
            try
            {
                await candidate.OpenAsync(cancellationToken);
            }
            catch
            {
                await candidate.DisposeAsync();
                throw;
            }

            connection = candidate;
            return connection;
        }
        finally
        {
            connectionGate.Release();
        }
    }

    public async ValueTask BeginTransactionAsync(CancellationToken cancellationToken)
    {
        await operationGate.WaitAsync(cancellationToken);
        try
        {
            if (transaction is null)
            {
                transaction = (SqlTransaction)await (await GetConnectionAsync(cancellationToken))
                    .BeginTransactionAsync(cancellationToken);
            }
        }
        finally
        {
            operationGate.Release();
        }
    }

    public async ValueTask CommitTransactionAsync(CancellationToken cancellationToken)
    {
        await operationGate.WaitAsync(cancellationToken);
        try
        {
            if (transaction is not null)
            {
                await transaction.CommitAsync(cancellationToken);
                await transaction.DisposeAsync();
                transaction = null;
            }
        }
        finally
        {
            operationGate.Release();
        }
    }

    public async ValueTask RollbackTransactionAsync()
    {
        await operationGate.WaitAsync();
        try
        {
            if (transaction is not null)
            {
                await using var current = transaction;
                transaction = null;
                if (current.Connection is not null)
                {
                    await current.RollbackAsync();
                }
            }
        }
        finally
        {
            operationGate.Release();
        }
    }

    internal async ValueTask<int> ExecuteBatchAsync<TEntity>(
        IEnumerable<SqlServerCommand?> commands, bool checkExistence, CancellationToken cancellationToken)
    {
        await operationGate.WaitAsync(cancellationToken);
        try
        {
            return await RelationalBatch.ExecuteAsync<TEntity>(
                await GetConnectionAsync(cancellationToken), transaction, commands, checkExistence, cancellationToken);
        }
        finally
        {
            operationGate.Release();
        }
    }

    internal async ValueTask<SqlServerCommandLease> CreateCommandAsync(
        SqlServerCommand command,
        CancellationToken cancellationToken)
    {
        await operationGate.WaitAsync(cancellationToken);
        try
        {
            var result = (await GetConnectionAsync(cancellationToken)).CreateCommand();
            result.CommandText = command.Sql;
            result.Transaction = transaction;
            foreach (var parameter in command.Parameters)
            {
                result.Parameters.AddWithValue(parameter.Name, parameter.Value ?? DBNull.Value);
            }

            return new SqlServerCommandLease(result, operationGate);
        }
        catch
        {
            operationGate.Release();
            throw;
        }
    }

    public async ValueTask DisposeAsync()
    {
        await operationGate.WaitAsync();
        try
        {
            await connectionGate.WaitAsync();
            try
            {
                if (transaction is not null)
                {
                    await transaction.DisposeAsync();
                }

                if (connection is not null)
                {
                    await connection.DisposeAsync();
                }
            }
            finally
            {
                connectionGate.Release();
            }
        }
        finally
        {
            operationGate.Release();
            connectionGate.Dispose();
            operationGate.Dispose();
        }
    }
}

internal sealed class SqlServerCommandLease(
    SqlCommand command,
    SemaphoreSlim operationGate) : IAsyncDisposable
{
    private int disposed;

    public Task<int> ExecuteNonQueryAsync(CancellationToken cancellationToken) =>
        command.ExecuteNonQueryAsync(cancellationToken);

    public Task<SqlDataReader> ExecuteReaderAsync(CancellationToken cancellationToken) =>
        command.ExecuteReaderAsync(cancellationToken);

    public Task<object?> ExecuteScalarAsync(CancellationToken cancellationToken) =>
        command.ExecuteScalarAsync(cancellationToken);

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref disposed, 1) != 0)
        {
            return;
        }

        try
        {
            await command.DisposeAsync();
        }
        finally
        {
            operationGate.Release();
        }
    }
}
