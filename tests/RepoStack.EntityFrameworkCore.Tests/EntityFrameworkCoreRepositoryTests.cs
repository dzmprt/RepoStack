using System.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace RepoStack.EntityFrameworkCore.Tests;

public sealed class EntityFrameworkCoreRepositoryTests
{
    [Fact]
    public async Task InsertsNewRootsAndForcesWritesEvenForUnchangedRows()
    {
        await using var db = new TestContext();
        await db.SeedAsync();
        var repository = db.Repository;
        Item[] items = [new() { Name = "first" }, new() { Name = "second" }];
        await repository.AddManyAsync(items, default);
        Assert.All(items, item => Assert.True(item.Id > 4));
        Assert.NotEqual(items[0].Id, items[1].Id);
        Assert.Null(db.Database.CurrentTransaction);
        await db.Items.ExecuteUpdateAsync(s => s.SetProperty(x => x.Name, "external"));
        items[1].Name = "edited";
        Assert.Equal(2, await repository.UpdateManyAsync(items, default));
        Assert.Equal(["first", "edited"], await db.Provider.ToArrayAsync(x => x.Id > 4, x => x.Name, default));
        await db.Items.ExecuteUpdateAsync(s => s.SetProperty(x => x.Name, "external"));
        Assert.Equal(1, await repository.UpdateAsync(items[0], default));
        Assert.Equal("first", (await db.Provider.SingleAsync(x => x.Id == items[0].Id, default)).Name);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task FailedBatchDoesNotCommitEarlierRows(bool insert)
    {
        await using var db = new TestContext();
        await db.SeedAsync();
        if (insert)
        {
            await Assert.ThrowsAsync<DbUpdateException>(() =>
                db.Repository.AddManyAsync([new Item { Id = -1 }, new Item { Id = 4 }], default).AsTask());
            Assert.Equal(4, await db.Items.CountAsync());
        }
        else
        {
            var rows = await db.Repository.ToArrayAsync(default);
            rows[0].Name = "changed";
            await db.Items.Where(x => x.Id == 4).ExecuteDeleteAsync();
            await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => db.Repository.UpdateManyAsync(rows, default).AsTask());
            Assert.Equal("C", (await db.Items.AsNoTracking().SingleAsync(x => x.Id == 1)).Name);
        }
        Assert.Empty(db.ChangeTracker.Entries());
    }

    [Theory]
    [InlineData("empty")]
    [InlineData("null element")]
    [InlineData("same instance")]
    [InlineData("same key")]
    public async Task RejectsInvalidBatchesBeforeSaving(string scenario)
    {
        await using var db = new TestContext();
        await db.SeedAsync();
        var item = new Item();
        Item[] batch = scenario switch
        {
            "empty" => [],
            "null element" => [item, null!],
            "same instance" => [item, item],
            "same key" => [new Item { Id = 7 }, new Item { Id = 7 }],
            _ => throw new ArgumentOutOfRangeException(nameof(scenario))
        };
        await Assert.ThrowsAsync<ArgumentException>("entities", () => db.Repository.AddManyAsync(batch, default).AsTask());
        Assert.Equal(4, await db.Items.CountAsync());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RejectsNullInputs(bool oneEntity)
    {
        await using var db = new TestContext();
        await Assert.ThrowsAsync<ArgumentNullException>(oneEntity ? "entity" : "entities", () => oneEntity
            ? db.Repository.AddAsync(null!, default).AsTask()
            : db.Repository.AddManyAsync(null!, default).AsTask());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task NeitherTrackedNorProviderRowsCanBeReinserted(bool tracked)
    {
        await using var db = new TestContext();
        await db.SeedAsync();
        var row = tracked ? await db.Repository.FirstAsync(default) : await db.Provider.FirstAsync(default);
        await Assert.ThrowsAsync<InvalidOperationException>(() => db.Repository.AddAsync(row, default).AsTask());
        Assert.Equal(4, await db.Items.CountAsync());
    }

    [Theory]
    [InlineData("detached")]
    [InlineData("no key")]
    [InlineData("provider")]
    [InlineData("deleted")]
    public async Task RequiresTrackedExistingRowsForUpdates(string state)
    {
        await using var db = new TestContext();
        await db.SeedAsync();
        var row = new Item { Id = 1 };
        switch (state)
        {
            case "no key":
                row.Id = 0;
                break;
            case "provider":
                row = (await db.Provider.ToArrayAsync(default))[0];
                db.Attach(row);
                break;
            case "deleted":
                db.Remove(row);
                break;
        }
        await Assert.ThrowsAsync<InvalidOperationException>(() => db.Repository.UpdateAsync(row, default).AsTask());
        Assert.Empty(db.ChangeTracker.Entries());
        Assert.Equal(4, await db.Items.CountAsync());
    }

    [Fact]
    public async Task InsertRejectsNewNavigationOutsideBatch()
    {
        await using var db = new TestContext();
        await db.SeedAsync();
        var row = new Item { Parent = new Item() };
        await Assert.ThrowsAsync<InvalidOperationException>(() => db.Repository.AddAsync(row, default).AsTask());
        Assert.Equal(4, await db.Items.CountAsync());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task UpdateRejectsImplicitInsertEvenWithChangeDetectionDisabled(bool conditional)
    {
        await using var db = new TestContext();
        await db.SeedAsync();
        db.ChangeTracker.AutoDetectChangesEnabled = false;
        var row = await db.Repository.FirstAsync(default);
        row.Parent = new Item();
        await Assert.ThrowsAsync<InvalidOperationException>(() => conditional
            ? db.Repository.UpdateAsync(row, x => x.Id == 1, default).AsTask()
            : db.Repository.UpdateAsync(row, default).AsTask());
        Assert.Equal(4, await db.Items.CountAsync());
    }

    [Fact]
    public async Task DeleteOneIgnoresPagingAndDetachesDeletedInstance()
    {
        await using var db = new TestContext();
        await db.SeedAsync();
        var row = await db.Repository.FirstAsync(default);
        Assert.Equal(1, await db.Repository.DeleteAsync(new Query<Item>(x => x.Id == 1, offset: 10), default));
        Assert.Equal(EntityState.Detached, db.Entry(row).State);
        Assert.Equal(1, await db.Repository.DeleteAsync(x => x.Id == 3, default));
        var remaining = await db.Provider.ToArrayAsync(null, x => x.Id, default);
        Assert.Equal([2, 4], remaining);
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("multiple")]
    [InlineData("no filter")]
    [InlineData("unrestricted batch")]
    public async Task RejectsUnsafeSelectionsWithoutDeletingRows(string selection)
    {
        await using var db = new TestContext();
        await db.SeedAsync();
        var repository = db.Repository;
        switch (selection)
        {
            case "missing":
                await Assert.ThrowsAsync<InvalidOperationException>(() => repository.DeleteAsync(x => x.Id < 0, default).AsTask());
                break;
            case "multiple":
                var query = new Query<Item>(x => x.Name == "C", limit: 1);
                await Assert.ThrowsAsync<InvalidOperationException>(() => repository.DeleteAsync(query, default).AsTask());
                break;
            case "no filter":
                await Assert.ThrowsAsync<ArgumentException>("query", () => repository.DeleteAsync(new Query<Item>(), default).AsTask());
                break;
            case "unrestricted batch":
                await Assert.ThrowsAsync<ArgumentException>("query",
                    () => repository.DeleteManyAsync(new Query<Item>(offset: 0), default).AsTask());
                break;
        }
        Assert.Equal(4, await db.Items.CountAsync());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task PagedAndFilteredDeletesSelectSameRowsWithOrWithoutTracking(bool tracked)
    {
        await using var db = new TestContext();
        await db.SeedAsync();
        var repository = db.Repository;
        var rows = tracked ? await repository.ToArrayAsync(default) : [];
        var page = new Query<Item>(orderings: [new QueryOrder<Item, int>(x => x.Id, true)], limit: 1, offset: 1);
        Assert.Equal(1, await repository.DeleteManyAsync(page, default));
        var remaining = await db.Provider.ToArrayAsync(null, x => x.Id, default);
        Assert.Equal([1, 2, 4], remaining);
        if (tracked)
        {
            Assert.Equal(EntityState.Detached, db.Entry(rows[2]).State);
        }
        Assert.Equal(1, await repository.DeleteManyAsync(new Query<Item>(offset: 2), default));
        Assert.Equal(1, await repository.DeleteManyAsync(new Query<Item>(x => x.Name == "C"), default));
        Assert.Equal(0, await repository.DeleteManyAsync(x => x.Id == 5, default));
        Assert.Equal(2, (await db.Provider.SingleAsync(default)).Id);
        Assert.Equal(1, await repository.DeleteAllAsync(default));
        Assert.Empty(await db.Items.ToArrayAsync());
    }

    [Fact]
    public async Task PagedDeleteMatchesTheReadWhenSortValuesTie()
    {
        await using var db = new TestContext();
        await db.SeedAsync();

        // The entity read and the key-only delete subquery can use different covering indexes.
        await db.Database.ExecuteSqlRawAsync("""
            CREATE INDEX IX_Items_Name_Id_Parent ON Items (Name, Id DESC, ParentId);
            CREATE INDEX IX_Items_Name ON Items (Name);
            """);
        var page = new Query<Item>(orderings: [new QueryOrder<Item, string>(x => x.Name, descending: true)], limit: 1);

        Assert.Equal(1, Assert.Single(await db.Provider.ToArrayAsync(page, default)).Id);
        Assert.Equal(1, await db.Repository.DeleteManyAsync(page, default));
        var remaining = await db.Provider.ToArrayAsync(null, x => x.Id, default);
        Assert.Equal([2, 3, 4], remaining);
    }

    [Fact]
    public async Task HooksReceiveInputsAndOnlyActuallyAffectedRows()
    {
        await using var db = new TestContext();
        await db.SeedAsync();
        var repository = new ObservingRepository(db);
        var item = new Item();
        Assert.False(await repository.AddAsync(item, rows => rows.Any(x => x.Id < 0), default));
        Assert.Same(item, Assert.Single(repository.Before));
        Assert.Empty(repository.After);
        await repository.AddAsync(item, default);
        Assert.Same(item, Assert.Single(repository.Before));
        Assert.Same(item, Assert.Single(repository.After));
        db.ChangeTracker.Clear();
        Assert.Equal(2, await repository.DeleteManyAsync(x => x.Name == "C", default));
        Assert.Empty(repository.Before);
        Assert.Equal([1, 3], repository.After.Select(x => x.Id).Order());
        Assert.All(repository.After, row => Assert.Equal(EntityState.Detached, db.Entry(row).State));
    }

    [Fact]
    public async Task ConditionalInsertReusesSerializableTransaction()
    {
        await using var db = new TestContext();
        await db.SeedAsync();
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        Assert.True(await db.Repository.AddAsync(new Item(), rows => rows.Any(), default));
        Assert.Same(transaction, db.Database.CurrentTransaction);
        await transaction.RollbackAsync();
        Assert.Equal(4, await db.Items.CountAsync());
    }

    [Fact]
    public async Task ConditionalInsertRejectsWeakerIsolation()
    {
        var options = new DbContextOptionsBuilder<TestContext>()
            .UseSqlite($"Data Source={Guid.NewGuid()};Mode=Memory;Cache=Shared;Pooling=False").Options;
        await using var db = new TestContext(options);
        await db.SeedAsync();
        var connection = (SqliteConnection)db.Database.GetDbConnection();
        await using var transaction = connection.BeginTransaction(IsolationLevel.ReadUncommitted, deferred: true);
        await db.Database.UseTransactionAsync(transaction);
        Assert.Equal(IsolationLevel.ReadUncommitted, transaction.IsolationLevel);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            db.Repository.AddAsync(new Item(), rows => rows.Any(), default).AsTask());
        Assert.Null(db.Database.CurrentTransaction);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task FailedConditionalInsertRollsBackAndReleasesTransaction(bool externalTransaction)
    {
        await using var db = new TestContext();
        await db.SeedAsync();
        if (externalTransaction)
        {
            await db.Database.BeginTransactionAsync();
            await db.Repository.AddAsync(new Item(), default);
            db.ChangeTracker.Clear();
        }
        await Assert.ThrowsAsync<DbUpdateException>(() =>
            db.Repository.AddAsync(new Item { Id = 1 }, rows => rows.Any(), default).AsTask());
        Assert.Null(db.Database.CurrentTransaction);
        Assert.Empty(db.ChangeTracker.Entries());
        Assert.Equal(4, await db.Items.CountAsync());
    }

    [Fact]
    public async Task ConditionalInsertSupportsMembershipInProjectedValues()
    {
        await using var db = new TestContext();
        await db.SeedAsync();
        var repository = db.Repository;
        Assert.False(await repository.AddAsync(new Item(), rows => rows.Select(x => x.Name).Contains("missing"), default));
        Assert.True(await repository.AddAsync(new Item(), rows => rows.Select(x => x.Name).Contains("A"), default));
        Assert.Equal(5, await db.Items.CountAsync());
    }

    private sealed class ObservingRepository(TestContext db)
        : EntityFrameworkCoreRepository<Item>(db, new TransactionManager(db))
    {
        public IReadOnlyList<Item> Before { get; private set; } = [];
        public IReadOnlyList<Item> After { get; private set; } = [];

        public override ValueTask OnBeforeStateChangeAsync(IReadOnlyList<Item> entities, CancellationToken cancellationToken)
        {
            Before = entities;
            return ValueTask.CompletedTask;
        }

        public override ValueTask OnAfterStateChangeAsync(IReadOnlyList<Item> entities, CancellationToken cancellationToken)
        {
            After = entities;
            return ValueTask.CompletedTask;
        }
    }
}
