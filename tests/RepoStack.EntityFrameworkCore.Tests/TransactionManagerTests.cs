using Microsoft.EntityFrameworkCore;
using Xunit;

namespace RepoStack.EntityFrameworkCore.Tests;

public sealed class TransactionManagerTests
{
    [Fact]
    public async Task RepeatedBeginReusesTransactionAndCommitPersistsWrites()
    {
        await using var db = new TestContext();
        await db.SeedAsync();
        var manager = new TransactionManager(db);
        Assert.False(manager.IsTransactionStarted);
        await manager.BeginTransactionIfNotExistsAsync(default);
        var original = db.Database.CurrentTransaction;
        Assert.True(manager.IsTransactionStarted);
        await manager.BeginTransactionIfNotExistsAsync(default);
        Assert.Same(original, db.Database.CurrentTransaction);
        await db.Repository.AddAsync(new Item(), default);

        await manager.CommitTransactionIfExistsAsync(default);
        await manager.CommitTransactionIfExistsAsync(default);
        await manager.RollbackTransactionIfExistsAsync();
        Assert.False(manager.IsTransactionStarted);
        Assert.Equal(5, await db.Items.CountAsync());
        Assert.Single(db.ChangeTracker.Entries());
    }

    [Fact]
    public async Task AutomaticTransactionStartsOnFirstWriteAndRollsBackAllChanges()
    {
        await using var db = new TestContext();
        await db.SeedAsync();
        var manager = new TransactionManager(db);
        var repository = new EntityFrameworkCoreRepository<Item>(db, manager, new RepoStackOptions(true));
        var row = await repository.FirstAsync(default);
        Assert.False(manager.IsTransactionStarted);
        row.Name = "changed";
        await repository.UpdateAsync(row, default);
        Assert.True(manager.IsTransactionStarted);
        await repository.AddAsync(new Item(), default);
        Assert.Equal(5, await db.Provider.CountAsync(default));

        await manager.RollbackTransactionIfExistsAsync();
        Assert.False(manager.IsTransactionStarted);
        Assert.Empty(db.ChangeTracker.Entries());
        Assert.Equal(4, await db.Provider.CountAsync(default));
        Assert.Equal("C", (await repository.FirstAsync(default)).Name);
    }
}
