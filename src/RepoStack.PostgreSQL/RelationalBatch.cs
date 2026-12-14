using System.Data.Common;

namespace RepoStack.PostgreSQL;

internal static class RelationalBatch
{
    // Keep materialization bounded and share the transaction across all chunks.
    internal static async ValueTask<int> ExecuteAsync<TEntity>(
        DbConnection connection, DbTransaction? transaction,
        IEnumerable<PostgreSqlCommand?> commands, bool checkExistence, CancellationToken token)
    {
        var affected = 0;
        await using var factory = connection.CreateCommand();
        foreach (var chunk in commands.OfType<PostgreSqlCommand>().Chunk(128))
        {
            token.ThrowIfCancellationRequested();
            await using var batch = connection.CreateBatch();
            batch.Transaction = transaction;
            foreach (var command in chunk)
            {
                var statement = batch.CreateBatchCommand();
                statement.CommandText = command.Sql;
                foreach (var (name, value) in command.Parameters)
                {
                    var parameter = factory.CreateParameter();
                    parameter.ParameterName = name;
                    parameter.Value = value ?? DBNull.Value;
                    statement.Parameters.Add(parameter);
                }
                batch.BatchCommands.Add(statement);
            }

            if (!checkExistence)
            {
                affected += await batch.ExecuteNonQueryAsync(token);
                continue;
            }

            await using var reader = await batch.ExecuteReaderAsync(token);
            for (var index = 0; index < chunk.Length; index++)
            {
                if ((index > 0 && !await reader.NextResultAsync(token)) || !await reader.ReadAsync(token))
                    throw MutationTransaction.MissingEntity<TEntity>();
            }
        }
        return affected;
    }
}
