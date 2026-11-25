namespace RepoStack;

internal static class UpdateBatch
{
    internal static InvalidOperationException MissingEntity<TEntity>() =>
        new($"Entity '{typeof(TEntity).Name}' with the specified key does not exist.");

    internal static async ValueTask<int> ExecuteAsync(
        ITransactionManager transactions,
        bool leaveTransactionOpen,
        Func<ValueTask<int>> update,
        CancellationToken cancellationToken)
    {
        var ownsTransaction = !transactions.IsTransactionStarted;
        if (ownsTransaction)
        {
            await transactions.BeginTransactionIfNotExistsAsync(cancellationToken);
        }

        try
        {
            var count = await update();
            if (ownsTransaction && !leaveTransactionOpen)
            {
                await transactions.CommitTransactionIfExistsAsync(cancellationToken);
            }

            return count;
        }
        catch
        {
            if (ownsTransaction)
            {
                await transactions.RollbackTransactionIfExistsAsync();
            }

            throw;
        }
    }
}
