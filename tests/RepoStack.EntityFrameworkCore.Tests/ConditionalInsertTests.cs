using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace RepoStack.EntityFrameworkCore.Tests;

public sealed class ConditionalInsertTests
{
    [Fact]
    public async Task EvaluatesAllOnAnEmptySetAndRejectsADuplicateWithoutTrackingIt()
    {
        await using var db = new TestContext();
        await db.Database.OpenConnectionAsync();
        await db.Database.EnsureCreatedAsync();
        IRepository<Item> repository = new EntityFrameworkCoreRepository<Item>(db, new TransactionManager(db));
        var first = new Item { Name = "Fantasy" };
        var duplicate = new Item { Name = first.Name };

        Assert.True(await repository.AddAsync(first, rows => rows.All(x => x.Name != first.Name), CancellationToken.None));
        Assert.False(await repository.AddAsync(duplicate, rows => rows.All(x => x.Name != duplicate.Name), CancellationToken.None));

        Assert.True(first.Id > 0);
        Assert.Equal(EntityState.Detached, db.Entry(duplicate).State);
        Assert.Null(db.Database.CurrentTransaction);
        Assert.Equal(1, await db.Items.CountAsync());
    }

    [Fact]
    public async Task CompoundConditionWorksWithEmptyAndNonemptyTables()
    {
        await using var db = new TestContext();
        await db.Database.OpenConnectionAsync();
        await db.Database.EnsureCreatedAsync();
        var repository = new EntityFrameworkCoreRepository<Item>(db, new TransactionManager(db));

        ValueTask<bool> AddAsync(string name)
        {
            return repository.AddAsync(new Item { Name = name },
                rows => !rows.Any(x => x.Name == name) && rows.Count() < 2, CancellationToken.None);
        }

        Assert.True(await AddAsync("one"));
        Assert.False(await AddAsync("one"));
        Assert.True(await AddAsync("two"));
        Assert.False(await AddAsync("three"));
        Assert.Equal(2, await db.Items.CountAsync());
    }

    [Fact]
    public async Task LeavesTheAutomaticTransactionOpenForRollback()
    {
        await using var db = new TestContext();
        await db.Database.OpenConnectionAsync();
        await db.Database.EnsureCreatedAsync();
        var manager = new TransactionManager(db);
        var repository = new EntityFrameworkCoreRepository<Item>(db, manager, new RepoStackOptions(true));

        Assert.True(await repository.AddAsync(new Item(), rows => rows.All(x => x.Id > 0), CancellationToken.None));
        Assert.True(manager.IsTransactionStarted);
        await manager.RollbackTransactionIfExistsAsync();
        Assert.Empty(await db.Items.ToArrayAsync());
    }

    [Fact]
    public async Task ConcurrentInsertsWithTheSameConditionOnlyWriteOnce()
    {
        var connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = Guid.NewGuid().ToString(),
            Mode = SqliteOpenMode.Memory,
            Cache = SqliteCacheMode.Shared,
            Pooling = false
        }.ToString();
        await using var anchor = new TestContext(connectionString);
        await anchor.Database.OpenConnectionAsync();
        await anchor.Database.EnsureCreatedAsync();
        var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        async Task<bool> InsertAsync()
        {
            await using var db = new TestContext(connectionString);
            var repository = new EntityFrameworkCoreRepository<Item>(db, new TransactionManager(db));
            var item = new Item { Name = "same" };
            await start.Task;
            return await repository.AddAsync(item, rows => rows.All(x => x.Name != item.Name), CancellationToken.None);
        }

        var attempts = new[] { InsertAsync(), InsertAsync(), InsertAsync() };
        start.SetResult();
        var results = await Task.WhenAll(attempts);

        Assert.Single(results, inserted => inserted);
        Assert.Equal(1, await anchor.Items.CountAsync());
    }

    private sealed class TestContext(string connectionString = "Data Source=:memory:") : DbContext
    {
        public DbSet<Item> Items => Set<Item>();

        protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
        {
            optionsBuilder.UseSqlite(connectionString);
        }
    }

    private sealed class Item
    {
        public int Id { get; set; }
        public string Name { get; set; } = "";
    }
}
