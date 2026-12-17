using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Xunit;

namespace RepoStack.EntityFrameworkCore.Tests;

public sealed class ContextExecutionTests
{
    [Fact]
    public async Task CancellationRollsBackClearsTrackingAndBlocksEveryWriterAndReader()
    {
        await using var db = new TestContext();
        await db.SeedAsync();
        var manager = new TransactionManager(db);
        await manager.BeginTransactionIfNotExistsAsync(default);
        await db.Repository.AddAsync(new Item(), default);
        var cause = await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => db.Provider.CountAsync(new CancellationToken(true)).AsTask());

        Assert.False(manager.IsTransactionStarted);
        Assert.Empty(db.ChangeTracker.Entries());
        Assert.Equal(4, await db.Items.CountAsync());
        await AssertBlocked(() => db.Repository.AddAsync(new Item(), default).AsTask());
        await AssertBlocked(() => new EntityFrameworkCoreProvider<Pair>(db).CountAsync(default).AsTask());
        await AssertBlocked(() => manager.BeginTransactionIfNotExistsAsync(default).AsTask());
        await AssertBlocked(() => manager.CommitTransactionIfExistsAsync(default).AsTask());
        await AssertBlocked(() => db.SaveChangesAsync());
        Assert.Same(cause, Assert.Throws<InvalidOperationException>(() => db.SaveChanges()).InnerException);
        await manager.RollbackTransactionIfExistsAsync();

        async Task AssertBlocked(Func<Task> operation)
        {
            var error = await Assert.ThrowsAsync<InvalidOperationException>(operation);
            Assert.Same(cause, error.InnerException);
        }
    }

    [Fact]
    public async Task FailureDoesNotFollowPooledContextIntoNextLease()
    {
        var options = new DbContextOptionsBuilder<TestContext>().UseSqlite("Data Source=:memory:").Options;
        var pool = new PooledDbContextFactory<TestContext>(options, poolSize: 1);
        var first = await pool.CreateDbContextAsync();
        var lease = first.ContextId;
        await using (first)
        {
            await first.SeedAsync();
            await Assert.ThrowsAsync<InvalidOperationException>(() => first.Repository.SingleAsync(default).AsTask());
        }

        await using var next = await pool.CreateDbContextAsync();
        Assert.Same(first, next);
        Assert.NotEqual(lease, next.ContextId);
        await next.SeedAsync();
        Assert.Equal(4, await next.Provider.CountAsync(default));
    }

    [Fact]
    public async Task RollbackFailurePreservesBothExceptionsAndClearsTracker()
    {
        var interceptor = new FailingRollback();
        var options = new DbContextOptionsBuilder<TestContext>().UseSqlite("Data Source=:memory:")
            .AddInterceptors(interceptor).Options;
        await using var db = new TestContext(options);
        await db.SeedAsync();
        await db.Database.BeginTransactionAsync();
        await db.Repository.FirstAsync(default);
        var error = await Assert.ThrowsAsync<AggregateException>(() => db.Provider.SingleAsync(default).AsTask());
        Assert.Collection(error.InnerExceptions,
            cause => Assert.IsType<InvalidOperationException>(cause),
            rollback => Assert.Same(interceptor.Error, rollback));
        Assert.Empty(db.ChangeTracker.Entries());
    }

    [Fact]
    public async Task CannotAttachExistingNavigationImplicitlyDuringUpdate()
    {
        await using var db = new TestContext();
        await db.SeedAsync();
        var row = await db.Repository.FirstAsync(default);
        row.Parent = new Item { Id = 2 };
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => db.Repository.UpdateAsync(row, default).AsTask());
        Assert.Contains("Load related entities", error.Message);
        Assert.Empty(db.ChangeTracker.Entries());
    }

    [Fact]
    public async Task FailedExplicitRollbackInvalidatesContextAndAllowsCleanup()
    {
        var interceptor = new FailingRollback();
        var options = new DbContextOptionsBuilder<TestContext>().UseSqlite("Data Source=:memory:")
            .AddInterceptors(interceptor).Options;
        await using var db = new TestContext(options);
        await db.SeedAsync();
        var manager = new TransactionManager(db);
        await manager.BeginTransactionIfNotExistsAsync(default);
        await db.Repository.AddAsync(new Item(), default);

        var error = await Assert.ThrowsAsync<IOException>(() => manager.RollbackTransactionIfExistsAsync().AsTask());
        Assert.Same(interceptor.Error, error);
        Assert.Empty(db.ChangeTracker.Entries());
        var readError = await Assert.ThrowsAsync<InvalidOperationException>(() => db.Provider.CountAsync(default).AsTask());
        Assert.Same(error, readError.InnerException);

        await manager.RollbackTransactionIfExistsAsync();
        Assert.False(manager.IsTransactionStarted);
        Assert.Equal(4, await db.Items.CountAsync());
        var saveError = await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
        Assert.Same(error, saveError.InnerException);
    }

    private sealed class FailingRollback : DbTransactionInterceptor
    {
        private bool _failed;
        public Exception Error { get; } = new IOException("Rollback failed");

        public override ValueTask<InterceptionResult> TransactionRollingBackAsync(DbTransaction transaction,
            TransactionEventData eventData, InterceptionResult result, CancellationToken cancellationToken = default)
        {
            if (!_failed)
            {
                _failed = true;
                throw Error;
            }
            return ValueTask.FromResult(result);
        }
    }
}
