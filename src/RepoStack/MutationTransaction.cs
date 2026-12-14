namespace RepoStack;

internal sealed class MutationTransaction
{
    internal static void ValidateBatch<TEntity>(
        TEntity[] entities,
        string parameterName,
        string methodName)
    {
        ArgumentNullException.ThrowIfNull(entities, parameterName);
        if (entities.Length == 0)
        {
            throw new ArgumentException(
                $"{methodName} requires at least one entity.",
                parameterName);
        }

        if (entities.Any(entity => entity is null))
        {
            throw new ArgumentException(
                $"{methodName} cannot contain null elements.",
                parameterName);
        }
    }

    internal static void RequireUniqueKeys(IEnumerable<object?[]> keys)
    {
        var seen = new HashSet<object?[]>(EqualityComparer<object?[]>.Create(
            System.Collections.StructuralComparisons.StructuralEqualityComparer.Equals,
            System.Collections.StructuralComparisons.StructuralEqualityComparer.GetHashCode));
        foreach (var key in keys)
        {
            if (!seen.Add(key))
                throw new ArgumentException("Update and upsert batches cannot contain duplicate keys.", "entities");
        }
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<object, SemaphoreSlim> Gates = new();

    internal static async ValueTask<IDisposable> EnterAsync(object owner, CancellationToken token)
    {
        var gate = Gates.GetValue(owner, static _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(token);
        return new Lease(gate);
    }

    private sealed class Lease(SemaphoreSlim gate) : IDisposable
    {
        public void Dispose() => gate.Release();
    }

    private bool writing;

    internal static InvalidOperationException MissingEntity<TEntity>() =>
        new($"Entity '{typeof(TEntity).Name}' with the specified key does not exist.");

    // Validation failures must not discard earlier work in a caller's transaction.
    internal void BeginWrite() => writing = true;

    internal static async ValueTask<int> ExecuteAsync(
        ITransactionManager transactions,
        bool leaveTransactionOpen,
        bool requireTransaction,
        Func<MutationTransaction, ValueTask<int>> operation,
        CancellationToken cancellationToken,
        bool alreadyEntered = false)
    {
        using var lease = alreadyEntered ? null : await EnterAsync(transactions, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        var ownsTransaction = !transactions.IsTransactionStarted && (requireTransaction || leaveTransactionOpen);
        if (ownsTransaction)
        {
            await transactions.BeginTransactionIfNotExistsAsync(cancellationToken);
        }

        var mutation = new MutationTransaction();
        try
        {
            var count = await operation(mutation);
            if (ownsTransaction && !leaveTransactionOpen)
            {
                await transactions.CommitTransactionIfExistsAsync(cancellationToken);
            }

            return count;
        }
        catch
        {
            if ((ownsTransaction || mutation.writing) && transactions.IsTransactionStarted)
            {
                await transactions.RollbackTransactionIfExistsAsync();
            }

            throw;
        }
    }
}
