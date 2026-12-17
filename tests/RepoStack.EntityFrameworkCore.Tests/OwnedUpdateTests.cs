using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Xunit;

namespace RepoStack.EntityFrameworkCore.Tests;

public sealed class OwnedUpdateTests
{
    [Theory]
    [InlineData("edit")]
    [InlineData("replace")]
    [InlineData("remove")]
    [InlineData("add")]
    public async Task WritesOwnedReferencesInTheSameStatement(string operation)
    {
        await using var db = new TestContext();
        var root = await db.SeedAsync(operation != "add");
        root.Version++;
        switch (operation)
        {
            case "edit":
                root.Details!.Name = "new";
                root.Details.Rating = null;
                root.Details.Address.City = "Paris";
                break;
            case "remove":
                root.Details = null;
                break;
            default:
                root.Details = new Detail { Name = "new", Address = new Address { City = "Paris" } };
                break;
        }

        Assert.Equal(1, await db.Repository.UpdateAsync(root, r => r.Version == 1, CancellationToken.None));
        Assert.StartsWith("UPDATE", Assert.Single(db.Commands));
        Assert.False(db.ChangeTracker.HasChanges());
        Assert.Equal(0, await db.SaveChangesAsync());
        var stored = await db.Roots.AsNoTracking().SingleAsync(x => x.Id == root.Id);
        Assert.Equal(2, stored.Version);
        if (operation == "remove")
        {
            Assert.Null(stored.Details);
        }
        else
        {
            Assert.Equal("new", stored.Details?.Name);
            Assert.Equal("Paris", stored.Details?.Address.City);
            Assert.Equal(operation == "edit" ? null : 4, stored.Details?.Rating);
        }
    }

    [Fact]
    public async Task RejectsAStaleOwnedChangeEvenWhenOnlyTheOwnedObjectChanged()
    {
        await using var db = new TestContext();
        var root = await db.SeedAsync(true);
        root.Details!.Name = "conflict";
        await Assert.ThrowsAsync<OptimisticLockException<Root>>(async () =>
            await db.Repository.UpdateAsync(root, r => r.Version == 99, CancellationToken.None));
        Assert.StartsWith("UPDATE", Assert.Single(db.Commands));
        Assert.Empty(db.ChangeTracker.Entries());
        Assert.Equal("old", await db.Roots.Select(r => r.Details!.Name).SingleAsync());
    }

    [Fact]
    public async Task UpdatesOnlyTheSelectedOwnersNestedValue()
    {
        await using var db = new TestContext();
        var root = await db.SeedAsync(true);
        var other = new Root { Details = new Detail() };
        db.Add(other);
        await db.SaveChangesAsync();
        db.Commands.Clear();
        root.Details!.Address.City = "Paris";
        other.Details.Address.City = "pending";

        await db.Repository.UpdateAsync(root, r => r.Version == 1, CancellationToken.None);

        Assert.Single(db.Commands);
        Assert.Equal(EntityState.Modified, db.Entry(other.Details.Address).State);
        Assert.Equal(EntityState.Unchanged, db.Entry(root.Details.Address).State);
        var stored = await db.Roots.AsNoTracking().OrderBy(r => r.Id).ToArrayAsync();
        Assert.Equal("Paris", stored[0].Details?.Address.City);
        Assert.Equal("Minsk", stored[1].Details?.Address.City);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RejectsChangesToASeparateTableBeforeWritingTheRoot(bool nested)
    {
        await using var db = new TestContext();
        await db.Database.OpenConnectionAsync();
        await db.Database.EnsureCreatedAsync();
        var root = new Root { Separate = new SeparateDetail() };
        db.Add(root);
        await db.SaveChangesAsync();
        db.Commands.Clear();
        root.Version++;
        if (nested)
        {
            root.Separate.Address.City = "Paris";
        }
        else
        {
            root.Separate.Name = "changed";
        }

        await Assert.ThrowsAsync<NotSupportedException>(async () =>
            await db.Repository.UpdateAsync(root, r => r.Version == 1, CancellationToken.None));

        Assert.Empty(db.Commands);
        Assert.Equal(1, await db.Roots.Select(r => r.Version).SingleAsync());
    }

    private sealed class TestContext : DbContext
    {
        public DbSet<Root> Roots => Set<Root>();
        public List<string> Commands { get; } = [];
        public EntityFrameworkCoreRepository<Root> Repository => new(this, new TransactionManager(this));

        protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
        {
            optionsBuilder.UseSqlite("Data Source=:memory:")
                .LogTo((id, _) => id == RelationalEventId.CommandExecuting,
                    data => Commands.Add(((CommandEventData)data).Command.CommandText));
        }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<Root>().OwnsOne(x => x.Details, owned => owned.OwnsOne(x => x.Address));
            modelBuilder.Entity<Root>().OwnsOne(x => x.Separate, owned =>
            {
                owned.ToTable("SeparateDetails");
                owned.OwnsOne(x => x.Address);
            });
        }

        public async Task<Root> SeedAsync(bool withDetails)
        {
            await Database.OpenConnectionAsync();
            await Database.EnsureCreatedAsync();
            var root = new Root { Details = withDetails ? new Detail() : null };
            Add(root);
            await SaveChangesAsync();
            Commands.Clear();
            return root;
        }
    }

    private sealed class Root
    {
        public int Id { get; set; }
        public int Version { get; set; } = 1;
        public Detail? Details { get; set; }
        public SeparateDetail? Separate { get; set; }
    }

    private sealed class SeparateDetail
    {
        public string Name { get; set; } = "old";
        public Address Address { get; set; } = new();
    }

    private sealed class Detail
    {
        public string Name { get; set; } = "old";
        public int Number { get; set; } = 5;
        public int? Rating { get; set; } = 4;
        public Address Address { get; set; } = new();
    }

    private sealed class Address
    {
        public string City { get; set; } = "Minsk";
    }
}
