using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Xunit;

namespace RepoStack.EntityFrameworkCore.Tests;

public sealed class ConditionalUpdateTests
{
    private sealed class TenantRepository(TestContext db)
        : EntityFrameworkCoreRepository<Item>(db, new TransactionManager(db))
    {
        protected override IQueryable<Item> Source => base.Source.Where(x => x.Tenant == 2);
    }

    [Fact]
    public async Task ConditionalUpdateRespectsTheRepositorySource()
    {
        await using var db = new TestContext();
        var item = await db.SeedAsync();
        item.Name = "outside scope";

        await Assert.ThrowsAsync<OptimisticLockException<Item>>(async () =>
            await new TenantRepository(db).UpdateAsync(item, x => x.Version == 1, CancellationToken.None));

        db.AssertSingleUpdate();
        Assert.Equal("initial", await db.Items.Where(x => x.Tenant == 1).Select(x => x.Name).SingleAsync());
    }

    [Fact]
    public async Task UnchangedEntityWritesAllColumnsInOneStatement()
    {
        await using var db = new TestContext();
        var item = await db.SeedAsync();
        await db.Items.ExecuteUpdateAsync(s => s.SetProperty(x => x.Name, "external"));
        db.Commands.Clear();

        var count = await db.Repository.UpdateAsync(item, x => x.Version == 1, CancellationToken.None);

        Assert.Equal(1, count);
        db.AssertSingleUpdate();
        Assert.False(db.ChangeTracker.HasChanges());
        var rows = await db.Items.AsNoTracking().OrderBy(x => x.Tenant).ToArrayAsync();
        Assert.Equal("initial", rows[0].Name);
        Assert.Equal("external", rows[1].Name);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WritesNestedComplexPropertiesAndAcceptsOnlyTheSuccessfulUpdate(bool changeVersion)
    {
        await using var db = new TestContext();
        var item = await db.SeedAsync();
        item.Address.Location.City = "Paris";
        if (changeVersion)
        {
            item.Version++;
        }

        await db.Repository.UpdateAsync(item, x => x.Version == 1, CancellationToken.None);

        db.AssertSingleUpdate();
        Assert.False(db.ChangeTracker.HasChanges());
        Assert.Equal(0, await db.SaveChangesAsync());
        var stored = await db.Items.AsNoTracking().SingleAsync(x => x.Tenant == 1);
        Assert.Equal("Paris", stored.Address.Location.City);
        Assert.Equal(item.Version, stored.Version);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task FailedConditionRejectsEvenAnUnchangedEntity(bool changeAddress)
    {
        await using var db = new TestContext();
        var item = await db.SeedAsync();
        if (changeAddress)
        {
            item.Address.Location.City = "Paris";
        }

        await Assert.ThrowsAsync<OptimisticLockException<Item>>(async () =>
            await db.Repository.UpdateAsync(item, x => x.Version == 99, CancellationToken.None));

        db.AssertSingleUpdate();
        Assert.Empty(db.ChangeTracker.Entries());
        Assert.Equal("Minsk", await db.Items.Where(x => x.Tenant == 1).Select(x => x.Address.Location.City).SingleAsync());
    }

    [Fact]
    public async Task OriginalConcurrencyTokenMustMatchEvenWhenThePredicateIsTrue()
    {
        await using var db = new TestContext();
        var item = await db.SeedAsync();
        await db.Items.ExecuteUpdateAsync(s => s.SetProperty(x => x.Version, 2));
        item.Name = "conflicting";
        db.Commands.Clear();

        await Assert.ThrowsAsync<OptimisticLockException<Item>>(async () =>
            await db.Repository.UpdateAsync(item, x => x.Name == "initial", CancellationToken.None));

        db.AssertSingleUpdate();
        Assert.Equal("initial", await db.Items.Where(x => x.Tenant == 1).Select(x => x.Name).SingleAsync());
    }

    [Fact]
    public async Task RemovingAnOptionalComplexValueDoesNotScheduleAnotherWrite()
    {
        await using var db = new TestContext();
        var item = await db.SeedAsync();
        item.Alternative = null;

        await db.Repository.UpdateAsync(item, x => x.Version == 1, CancellationToken.None);

        Assert.False(db.ChangeTracker.HasChanges());
        Assert.Equal(0, await db.SaveChangesAsync());
        db.AssertSingleUpdate();
        var stored = await db.Items.AsNoTracking().SingleAsync(x => x.Tenant == 1);
        Assert.Null(stored.Alternative);
    }

    [Fact]
    public async Task DoesNotWriteOrAcceptUnrelatedChanges()
    {
        await using var db = new TestContext();
        var item = await db.SeedAsync();
        var other = db.Items.Local.Single(x => x.Tenant == 2);
        other.Name = "pending";
        item.Name = "updated";

        await db.Repository.UpdateAsync(item, x => x.Version == 1, CancellationToken.None);

        db.AssertSingleUpdate();
        Assert.Equal(EntityState.Unchanged, db.Entry(item).State);
        Assert.Equal(EntityState.Modified, db.Entry(other).State);
        var stored = await db.Items.AsNoTracking().SingleAsync(x => x.Tenant == 2);
        Assert.Equal("initial", stored.Name);
    }

    [Fact]
    public async Task RemovingAnOptionalValueDoesNotOverwriteALaterWriteWhenAnotherRowIsPending()
    {
        await using var db = new TestContext();
        var item = await db.SeedAsync();
        var other = db.Items.Local.Single(x => x.Tenant == 2);
        other.Name = "pending";
        item.Alternative = null;

        await db.Repository.UpdateAsync(item, x => x.Version == 1, CancellationToken.None);

        db.AssertSingleUpdate();
        Assert.Equal(EntityState.Unchanged, db.Entry(item).State);
        Assert.Equal(EntityState.Modified, db.Entry(other).State);
        await db.Items.Where(x => x.Tenant == 1).ExecuteUpdateAsync(setters => setters
            .SetProperty(x => x.Version, 2)
            .SetProperty(x => x.Alternative, new Location { City = "Paris" }));
        Assert.Equal(1, await db.SaveChangesAsync());
        var stored = await db.Items.AsNoTracking().SingleAsync(x => x.Tenant == 1);
        Assert.Equal("Paris", stored.Alternative?.City);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DetectsChangesOnceForAConditionalUpdate(bool autoDetect)
    {
        await using var db = new TestContext();
        var item = await db.SeedAsync();
        db.ChangeTracker.AutoDetectChangesEnabled = autoDetect;
        var scans = 0;
        db.ChangeTracker.DetectingAllChanges += (_, _) => scans++;
        item.Address.Location.City = "Paris";

        await db.Repository.UpdateAsync(item, x => x.Version == 1, CancellationToken.None);

        Assert.Equal(1, scans);
        db.AssertSingleUpdate();
    }

    private sealed class TestContext : DbContext
    {
        public DbSet<Item> Items => Set<Item>();
        public List<string> Commands { get; } = [];
        public EntityFrameworkCoreRepository<Item> Repository => new(this, new TransactionManager(this));

        protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
        {
            optionsBuilder.UseSqlite("Data Source=:memory:")
                .LogTo((id, _) => id == RelationalEventId.CommandExecuting,
                    data => Commands.Add(((CommandEventData)data).Command.CommandText));
        }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            var item = modelBuilder.Entity<Item>();
            item.HasKey(x => new { x.Tenant, x.Id });
            item.Property(x => x.Version).IsConcurrencyToken();
            item.Property<int>("NameLength").HasComputedColumnSql("length(Name)");
            item.ComplexProperty(x => x.Alternative).IsRequired(false);
            item.ComplexProperty(x => x.Address).ComplexProperty(x => x.Location);
        }

        public async Task<Item> SeedAsync()
        {
            await Database.OpenConnectionAsync();
            await Database.EnsureCreatedAsync();
            var item = new Item { Tenant = 1 };
            Items.AddRange(item, new Item { Tenant = 2 });
            await SaveChangesAsync();
            Commands.Clear();
            return item;
        }

        public void AssertSingleUpdate()
        {
            var sql = Assert.Single(Commands);
            Assert.StartsWith("UPDATE", sql);
            Assert.Contains("WHERE", sql);
        }
    }

    private sealed class Item
    {
        public int Tenant { get; init; }
        public int Id { get; init; } = 7;
        public int Version { get; set; } = 1;
        public string Name { get; set; } = "initial";
        public Location? Alternative { get; set; } = new();
        public Address Address { get; set; } = new();
    }

    private sealed class Address
    {
        public Location Location { get; set; } = new();
    }

    private sealed class Location
    {
        public int Zip { get; set; } = 42;
        public string City { get; set; } = "Minsk";
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ComplexStructChecksOriginalTokenAndWritesCurrentFields(bool concurrentWrite)
    {
        await using var db = new RevisionContext();
        await db.Database.OpenConnectionAsync();
        await db.Database.EnsureCreatedAsync();
        var document = new Document { Revision = new Revision(1, "initial") };
        db.Add(document);
        await db.SaveChangesAsync();
        var repository = new EntityFrameworkCoreRepository<Document>(db, new TransactionManager(db));
        document.Revision = new Revision(2, "edited");
        document.Summary.Title = "edited";

        if (concurrentWrite)
        {
            await db.Set<Document>().ExecuteUpdateAsync(s => s.SetProperty(x => x.Revision.Version, 3));
            await Assert.ThrowsAsync<OptimisticLockException<Document>>(() =>
                repository.UpdateAsync(document, x => x.Id == document.Id, default).AsTask());
        }
        else
        {
            Assert.Equal(1, await repository.UpdateAsync(document, x => x.Id == document.Id, default));
            Assert.False(db.ChangeTracker.HasChanges());
        }

        var stored = await db.Set<Document>().AsNoTracking().SingleAsync();
        Assert.Equal(concurrentWrite ? 3 : 6, stored.Summary.Length);
        Assert.Equal(concurrentWrite ? new Revision(3, "initial") : new Revision(2, "edited"), stored.Revision);
    }

    private sealed class RevisionContext : DbContext
    {
        protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
        {
            optionsBuilder.UseSqlite("Data Source=:memory:");
        }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            var document = modelBuilder.Entity<Document>();
            document.ComplexProperty(x => x.Summary).Property(x => x.Length)
                .HasComputedColumnSql("length(Summary_Title)");
            document.ComplexProperty(x => x.Revision)
                .Property(x => x.Version).IsConcurrencyToken();
        }
    }

    private sealed class Document
    {
        public int Id { get; set; }
        public Revision Revision { get; set; }
        public Summary Summary { get; set; } = new();
    }

    private sealed class Summary
    {
        public int Length { get; set; }
        public string Title { get; set; } = "old";
    }

    private record struct Revision(int Version, string Text);
}
