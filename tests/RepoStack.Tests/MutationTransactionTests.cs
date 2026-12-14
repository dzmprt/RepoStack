namespace RepoStack.Tests;

public sealed class MutationTransactionTests
{
    [Theory]
    [InlineData(false, false, false, false)]
    [InlineData(false, true, false, true)]
    [InlineData(false, false, true, false)]
    [InlineData(true, true, false, false)]
    public async Task OnlyCommitsTransactionsItOwnsUnlessLeftOpen(
        bool active, bool required, bool leaveOpen, bool commit)
    {
        var manager = new TransactionManager(active);

        var count = await MutationTransaction.ExecuteAsync(manager, leaveOpen, required,
            _ => ValueTask.FromResult(3), default);

        Assert.Equal(3, count);
        Assert.Equal(!active && (required || leaveOpen), manager.Began);
        Assert.Equal(commit, manager.Committed);
        Assert.Equal(active || leaveOpen, manager.IsTransactionStarted);
        Assert.False(manager.RolledBack);
    }

    [Theory]
    [InlineData(false, false, true)]
    [InlineData(true, false, false)]
    [InlineData(true, true, true)]
    public async Task FailurePreservesCallerTransactionOnlyBeforeWriting(
        bool active, bool writing, bool rollback)
    {
        var manager = new TransactionManager(active);
        var failure = new InvalidOperationException();

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            MutationTransaction.ExecuteAsync(manager, false, true, mutation =>
            {
                if (writing)
                    mutation.BeginWrite();
                throw failure;
            }, default).AsTask());

        Assert.Same(failure, error);
        Assert.Equal(rollback, manager.RolledBack);
        Assert.Equal(!rollback, manager.IsTransactionStarted);
        Assert.False(manager.Committed);
    }

    [Fact]
    public void DuplicateKeysAreComparedByAllComponentsIncludingByteContents()
    {
        object?[] key = [1, new byte[] { 2 }];
        MutationTransaction.RequireUniqueKeys([key, [2, new byte[] { 2 }], [1, new byte[] { 3 }]]);
        Assert.Throws<ArgumentException>(() =>
            MutationTransaction.RequireUniqueKeys([key, [1, new byte[] { 2 }]]));
    }

    private sealed class TransactionManager(bool active) : ITransactionManager
    {
        public bool IsTransactionStarted { get; private set; } = active;
        public bool Began { get; private set; }
        public bool Committed { get; private set; }
        public bool RolledBack { get; private set; }

        public ValueTask BeginTransactionIfNotExistsAsync(CancellationToken cancellationToken)
        {
            Began = true;
            IsTransactionStarted = true;
            return ValueTask.CompletedTask;
        }

        public ValueTask CommitTransactionIfExistsAsync(CancellationToken cancellationToken)
        {
            Committed = true;
            IsTransactionStarted = false;
            return ValueTask.CompletedTask;
        }

        public ValueTask RollbackTransactionIfExistsAsync()
        {
            RolledBack = true;
            IsTransactionStarted = false;
            return ValueTask.CompletedTask;
        }
    }
}
