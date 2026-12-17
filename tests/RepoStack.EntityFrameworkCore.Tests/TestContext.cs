using Microsoft.EntityFrameworkCore;

namespace RepoStack.EntityFrameworkCore.Tests;

internal sealed class TestContext(DbContextOptions<TestContext> options) : DbContext(options)
{
    public TestContext() : this(new DbContextOptionsBuilder<TestContext>().UseSqlite("Data Source=:memory:").Options) { }

    public DbSet<Item> Items => Set<Item>();
    public IProvider<Item> Provider => new EntityFrameworkCoreProvider<Item>(this);
    public IRepository<Item> Repository => new EntityFrameworkCoreRepository<Item>(this, new TransactionManager(this));

    public async Task SeedAsync()
    {
        await Database.OpenConnectionAsync();
        await Database.EnsureCreatedAsync();
        Items.AddRange(new Item { Id = 1, Name = "C" }, new Item { Id = 2, Name = "A" },
            new Item { Id = 3, Name = "C" }, new Item { Id = 4, Name = "B" });
        await SaveChangesAsync();
        ChangeTracker.Clear();
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Pair>().HasKey(p => new { p.Group, p.Number });
        modelBuilder.Entity<Label>().HasNoKey().ToSqlQuery("SELECT Name FROM Items");
    }
}

internal sealed class Item
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public Item? Parent { get; set; }
}

internal sealed record Pair(int Group, int Number);
internal sealed record Label(string Name);
