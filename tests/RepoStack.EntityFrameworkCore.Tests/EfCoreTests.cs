using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RepoStack;

namespace RepoStack.EntityFrameworkCore.Tests;

public sealed class EfCoreTests
{
    private sealed class Item
    {
        public int Id { get; set; }
        public string Name { get; set; } = null!;
        public int Score { get; set; }
        [System.ComponentModel.DataAnnotations.ConcurrencyCheck]
        public int Version { get; set; }
    }

    private sealed class TestDbContext(DbContextOptions<TestDbContext> options) : DbContext(options)
    {
        public bool FailNextSave { get; set; }

        public DbSet<Item> Items => Set<Item>();
        public DbSet<ShadowItem> ShadowItems => Set<ShadowItem>();

        public override Task<int> SaveChangesAsync(
            CancellationToken cancellationToken = default)
        {
            if (FailNextSave)
            {
                FailNextSave = false;
                throw new InvalidOperationException("Simulated save failure.");
            }

            return base.SaveChangesAsync(cancellationToken);
        }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<ShadowItem>(builder =>
            {
                builder.Property<int>("TenantId");
                builder.HasKey("TenantId", nameof(ShadowItem.Code));
            });
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DetachedWriteRejectsStaleVersion(bool upsert)
    {
        var (connection, context) = CreateContext();
        await using (connection)
        await using (context)
        {
            context.ChangeTracker.Clear();
            var repository = new BaseEntityFrameworkCoreRepository<Item>(
                context, new EntityFrameworkCoreTransactionManager(context));
            var item = await repository.SingleAsync(x => x.Id == 1, default);
            await context.Items.Where(x => x.Id == 1).ExecuteUpdateAsync(s =>
                s.SetProperty(x => x.Version, 1).SetProperty(x => x.Name, "other"));
            item.Name = "stale";
            await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() =>
                (upsert ? repository.UpsertAsync(item, default) : repository.UpdateAsync(item, default)).AsTask());
            Assert.Equal("other", (await context.Items.AsNoTracking().SingleAsync(x => x.Id == 1)).Name);
        }
    }

    [Fact]
    public async Task DistinctEntitiesRespectStableOrderingAndPaging()
    {
        var (connection, context) = CreateContext();
        await using (connection)
        await using (context)
        {
            var provider = new BaseEntityFrameworkCoreProvider<Item>(context);
            var all = await provider.DistinctAsync(new Query<Item>(), default);
            Assert.Equal([1, 2, 3], all.Select(row => row.Id).Order());
            var query = new Query<Item>(orderings: [new QueryOrder<Item, int>(row => row.Score, true)],
                limit: 1, offset: 1);
            Assert.Equal(2, Assert.Single(await provider.DistinctAsync(query, default)).Id);
            Assert.Equal(1, (await provider.FirstAsync(default(CancellationToken))).Id);
            Assert.Equal(3, (await provider.FirstAsync(null, query.Orderings.ToArray(), 1, 1, default)).Id);
            Assert.Equal(2, (await provider.FirstAsync(row => row.Id > 1, default)).Id);
            Assert.Null(await provider.FirstOrDefaultAsync(row => row.Score < 0, default));
            Assert.Null(await provider.SingleOrDefaultAsync(row => row.Score < 0, default));
            Assert.Equal(3L, await provider.MaxAsync(row => (long)row.Score, default));
            Assert.Equal("two", await provider.MaxAsync(row => row.Name, default));
        }
    }

    [Fact]
    public async Task SqliteTranslatesBooleanAndIntegerExclusiveOr()
    {
        var (connection, context) = CreateContext();
        await using (connection)
        await using (context)
        {
            var provider = new BaseEntityFrameworkCoreProvider<Item>(context);
            var query = new Query<Item, int>(row => (row.Score > 1) ^ (row.Id == 3), row => row.Score ^ 3);
            Assert.Equal(1, Assert.Single(await provider.ToArrayAsync(query, default)));
        }
    }

    [Fact]
    public async Task GeneratedKeysDoNotImplyPersistenceAfterRollback()
    {
        var (connection, context) = CreateContext();
        await using (connection)
        await using (context)
        {
            var manager = new EntityFrameworkCoreTransactionManager(context);
            var repository = new BaseEntityFrameworkCoreRepository<Item>(context, manager);
            await manager.BeginTransactionIfNotExistsAsync(default);
            var rows = new[] { new Item { Name = "first" }, new Item { Name = "second" } };
            Assert.Equal(2, await repository.UpsertManyAsync(rows, default));
            Assert.NotEqual(rows[0].Id, rows[1].Id);
            await manager.RollbackTransactionIfExistsAsync();
            Assert.Equal(3, await repository.CountAsync(default));
            Assert.Empty(context.ChangeTracker.Entries());
        }
    }

    [Fact]
    public async Task CancelDuringBatchSaveRollsBackEarlierWrites()
    {
        var (connection, context) = CreateContext();
        await using (connection)
        await using (context)
        {
            var manager = new EntityFrameworkCoreTransactionManager(context);
            var repository = new BaseEntityFrameworkCoreRepository<Item>(context, manager);
            await manager.BeginTransactionIfNotExistsAsync(default);
            await repository.AddAsync(new Item { Name = "prior" }, default);
            using var cancellation = new CancellationTokenSource();
            context.SavingChanges += (_, _) => cancellation.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                repository.UpdateManyAsync([new Item { Id = 1, Name = "first" },
                    new Item { Id = 2, Name = "second" }], cancellation.Token).AsTask());
            Assert.False(manager.IsTransactionStarted);
            Assert.True(context.ChangeTracker.AutoDetectChangesEnabled);
            Assert.Equal(3, await repository.CountAsync(default));
            Assert.Equal("one", (await repository.SingleAsync(x => x.Id == 1, default)).Name);
        }
    }

    private sealed class ShadowItem
    {
        public string Code { get; set; } = null!;
        public string Name { get; set; } = null!;
    }

    private sealed class NullSelectorQuery : IQuery<Item, string>
    {
        public System.Linq.Expressions.Expression<Func<Item, string>> Selector => null!;
        public System.Linq.Expressions.Expression<Func<Item, bool>>? Predicate => null;
        public int? Limit => null;
        public int? Offset => null;
        public IReadOnlyList<IQueryOrder<Item>> Orderings => [];
        public IQueryable<string> ApplyQuery(IQueryable<Item> source) => throw new NotSupportedException();
    }

    private sealed class ApplyFilteredQuery : IQuery<Item>
    {
        public System.Linq.Expressions.Expression<Func<Item, bool>>? Predicate => null;
        public int? Limit => null;
        public int? Offset => null;
        public IReadOnlyList<IQueryOrder<Item>> Orderings => [];

        public IQueryable<Item> ApplyQuery(IQueryable<Item> source) =>
            source.Where(item => item.Id == 1);
    }

    private sealed class ApplyFilteredProjectedQuery(int id = 1) : IQuery<Item, int>
    {
        public System.Linq.Expressions.Expression<Func<Item, int>> Selector =>
            item => item.Id;
        public System.Linq.Expressions.Expression<Func<Item, bool>>? Predicate => null;
        public int? Limit => null;
        public int? Offset => null;
        public IReadOnlyList<IQueryOrder<Item>> Orderings => [];

        public IQueryable<int> ApplyQuery(IQueryable<Item> source) =>
            source.Where(item => item.Id == id).Select(Selector);
    }

    private sealed class PagedCustomQuery : IQuery<Item>
    {
        public System.Linq.Expressions.Expression<Func<Item, bool>>? Predicate =>
            item => item.Score > 0;
        public int? Limit => 1;
        public int? Offset => 1;
        public IReadOnlyList<IQueryOrder<Item>> Orderings =>
            [new QueryOrder<Item, int>(item => item.Score)];

        public IQueryable<Item> ApplyQuery(IQueryable<Item> source) =>
            new Query<Item>(Predicate, Orderings).ApplyQuery(source)
                .Take(2)
                .Skip(Offset!.Value)
                .Take(Limit!.Value);
    }

    private sealed class PagedCustomProjectedQuery : IQuery<Item, int>
    {
        public System.Linq.Expressions.Expression<Func<Item, int>> Selector =>
            item => item.Id;
        public System.Linq.Expressions.Expression<Func<Item, bool>>? Predicate =>
            item => item.Score > 0;
        public int? Limit => 1;
        public int? Offset => 1;
        public IReadOnlyList<IQueryOrder<Item>> Orderings =>
            [new QueryOrder<Item, int>(item => item.Score)];

        public IQueryable<int> ApplyQuery(IQueryable<Item> source) =>
            new Query<Item, int>(Predicate, Selector, Orderings)
                .ApplyQuery(source)
                .Take(2)
                .Skip(Offset!.Value)
                .Take(Limit!.Value);
    }

    private static (SqliteConnection Connection, TestDbContext Context) CreateContext()
    {
        var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        var options = new DbContextOptionsBuilder<TestDbContext>()
            .UseSqlite(connection)
            .Options;
        var context = new TestDbContext(options);
        context.Database.EnsureCreated();
        context.Items.AddRange(
            new Item { Name = "one", Score = 1 },
            new Item { Name = "two", Score = 2 },
            new Item { Name = "three", Score = 3 });
        context.SaveChanges();
        context.ChangeTracker.Clear();
        return (connection, context);
    }

    [Fact]
    public async Task ProviderSupportsUnspecifiedQueriesAndNoTracking()
    {
        var (connection, context) = CreateContext();
        await using (connection)
        await using (context)
        {
            var provider = new BaseEntityFrameworkCoreProvider<Item>(context);

            Assert.Equal(3, (await provider.ToArrayAsync(CancellationToken.None)).Length);
            Assert.NotNull(await provider.FirstOrDefaultAsync(CancellationToken.None));
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                provider.SingleOrDefaultAsync(CancellationToken.None).AsTask());
            Assert.True(await provider.AnyAsync(CancellationToken.None));
            Assert.Empty(context.ChangeTracker.Entries());
        }
    }

    [Fact]
    public void ProviderRejectsNullContext()
    {
        Assert.Throws<ArgumentNullException>(() =>
            new BaseEntityFrameworkCoreProvider<Item>(null!));
    }

    [Fact]
    public async Task ProviderSupportsFilteredProjectedAndCountOperations()
    {
        var (connection, context) = CreateContext();
        await using (connection)
        await using (context)
        {
            var provider = new BaseEntityFrameworkCoreProvider<Item>(context);
            var query = new Query<Item>(item => item.Score > 1,
                new[] { new QueryOrder<Item, int>(item => item.Score, descending: true) }, limit: 2);
            var projectedQuery = new Query<Item, string>(item => item.Score > 1, item => item.Name,
                new[] { new QueryOrder<Item, int>(item => item.Score, descending: true) });

            Assert.Equal(2, await provider.CountAsync(query, CancellationToken.None));
            Assert.Equal(2, await provider.CountAsync(projectedQuery, CancellationToken.None));
            Assert.Equal(new[] { "three", "two" }, await provider.ToArrayAsync(projectedQuery, CancellationToken.None));
            Assert.True(await provider.AnyAsync(projectedQuery, CancellationToken.None));
            Assert.Equal("three", await provider.FirstOrDefaultAsync(projectedQuery, CancellationToken.None));
            Assert.Equal("two", await provider.SingleOrDefaultAsync(
                new Query<Item, string>(item => item.Score == 2, item => item.Name), CancellationToken.None));
            Assert.Null(await provider.FirstOrDefaultAsync(
                new Query<Item>(item => item.Score == 999), CancellationToken.None));
        }

    }

    [Fact]
    public async Task ProviderHonorsCustomQueryApplicationForCountAndFirst()
    {
        var (connection, context) = CreateContext();
        await using (connection)
        await using (context)
        {
            var provider = new BaseEntityFrameworkCoreProvider<Item>(context);
            var query = new ApplyFilteredQuery();

            Assert.Equal(1, await provider.CountAsync(query, CancellationToken.None));
            Assert.Equal(1, (await provider.FirstAsync(query, CancellationToken.None)).Id);
            Assert.Equal(
                1,
                await provider.SingleOrDefaultAsync(
                    new ApplyFilteredProjectedQuery(),
                    CancellationToken.None));
        }
    }

    [Fact]
    public async Task CustomQueriesIgnorePaginationForFirstSingleAndCount()
    {
        var (connection, context) = CreateContext();
        await using (connection)
        await using (context)
        {
            var provider = new BaseEntityFrameworkCoreProvider<Item>(context);

            Assert.Equal(1, (await provider.FirstAsync(
                new PagedCustomQuery(),
                CancellationToken.None)).Id);
            Assert.Equal(1, await provider.FirstAsync(
                new PagedCustomProjectedQuery(),
                CancellationToken.None));
            Assert.Equal(2, await provider.CountAsync(
                new PagedCustomQuery(),
                CancellationToken.None));
            Assert.Equal(2, await provider.CountAsync(
                new PagedCustomProjectedQuery(),
                CancellationToken.None));
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                provider.SingleAsync(
                    new PagedCustomQuery(),
                    CancellationToken.None).AsTask());
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                provider.SingleAsync(
                    new PagedCustomProjectedQuery(),
                    CancellationToken.None).AsTask());
        }
    }

    [Fact]
    public async Task ProjectedAnyDoesNotEvaluateTheSelector()
    {
        var (connection, context) = CreateContext();
        await using (connection)
        await using (context)
        {
            var provider = new BaseEntityFrameworkCoreProvider<Item>(context);

            var result = await provider.AnyAsync(
                new Query<Item, string>(
                    item => item.Score > 1,
                    item => ThrowSelector(item)),
                CancellationToken.None);

            Assert.True(result);
        }
    }

    private static string ThrowSelector(Item _) =>
        throw new InvalidOperationException("The selector must not run.");

    [Fact]
    public async Task ProjectedAnyHonorsCustomQueryApplication()
    {
        var (connection, context) = CreateContext();
        await using (connection)
        await using (context)
        {
            var provider = new BaseEntityFrameworkCoreProvider<Item>(context);

            Assert.True(await provider.AnyAsync(new ApplyFilteredProjectedQuery(), CancellationToken.None));
            Assert.False(await provider.AnyAsync(new ApplyFilteredProjectedQuery(-1), CancellationToken.None));
        }
    }

    [Fact]
    public async Task ProviderSupportsExpressionBasedOverloads()
    {
        var (connection, context) = CreateContext();
        await using (connection)
        await using (context)
        {
            var provider = new BaseEntityFrameworkCoreProvider<Item>(context);
            var orderings = new IQueryOrder<Item>[]
            {
                new QueryOrder<Item, int>(item => item.Score, descending: true)
            };

            Assert.Equal("two", (await provider.ToArrayAsync(
                item => item.Score > 0, orderings, limit: 1, offset: 1, CancellationToken.None))[0].Name);
            Assert.Equal("three", (await provider.FirstOrDefaultAsync(
                item => item.Score > 0, orderings, limit: 1, offset: 1, CancellationToken.None))!.Name);
            Assert.Equal("two", (await provider.SingleOrDefaultAsync(
                item => item.Score == 2, [], null, null, CancellationToken.None))!.Name);
            Assert.Equal("three", (await provider.FirstOrDefaultAsync(
                item => item.Score > 0, orderings, limit: -1, offset: -1, CancellationToken.None))!.Name);
            Assert.Equal("two", (await provider.SingleOrDefaultAsync(
                item => item.Score == 2, [], limit: -1, offset: -1, CancellationToken.None))!.Name);
            Assert.Equal("two", (await provider.SingleAsync(item => item.Score == 2, CancellationToken.None)).Name);
            Assert.Equal(2, await provider.CountAsync(item => item.Score > 1, CancellationToken.None));
            Assert.True(await provider.AnyAsync(item => item.Name == "three", CancellationToken.None));
        }
    }

    [Fact]
    public async Task ProviderSupportsFirstDistinctAndAggregates()
    {
        var (connection, context) = CreateContext();
        await using (connection)
        await using (context)
        {
            var provider = new BaseEntityFrameworkCoreProvider<Item>(context);
            var ordered = new Query<Item>(
                item => item.Score > 0,
                [new QueryOrder<Item, int>(item => item.Score, descending: true)]);

            Assert.Equal("three", (await provider.FirstAsync(ordered, CancellationToken.None)).Name);
            Assert.Equal(
                ["three", "two"],
                (await provider.DistinctAsync(
                        new Query<Item, string>(
                            item => item.Score > 1,
                            item => item.Name,
                            [new QueryOrder<Item, int>(
                                item => item.Score,
                                descending: true)]),
                        CancellationToken.None))
                    .Order()
                    .ToArray());
            Assert.Equal(1L, await provider.MinAsync(item => (long)item.Score, CancellationToken.None));
            Assert.Equal(3L, await provider.MaxAsync(item => (long)item.Score, CancellationToken.None));
            Assert.Equal("one", await provider.MinAsync(item => item.Name, CancellationToken.None));
            Assert.Equal("two", await provider.MaxAsync(
                item => item.Name,
                new Query<Item>(item => item.Score < 3),
                CancellationToken.None));
            Assert.Null(await provider.MaxAsync(
                item => (long)item.Score,
                new Query<Item>(item => item.Score > 999),
                CancellationToken.None));
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                provider.FirstAsync(
                    new Query<Item>(item => item.Score > 999),
                    CancellationToken.None).AsTask());
        }
    }

    [Fact]
    public async Task DistinctAsyncRemovesDuplicateProjectedValues()
    {
        var (connection, context) = CreateContext();
        await using (connection)
        await using (context)
        {
            context.Items.Add(new Item { Name = "another-three", Score = 3 });
            await context.SaveChangesAsync();
            var provider = new BaseEntityFrameworkCoreProvider<Item>(context);

            var result = await provider.DistinctAsync(
                new Query<Item, int>(null, item => item.Score),
                CancellationToken.None);

            Assert.Equal([1, 2, 3], result.Order());
        }
    }

    [Fact]
    public async Task DistinctAsyncPreservesOrderingBeforeProjection()
    {
        var (connection, context) = CreateContext();
        await using (connection)
        await using (context)
        {
            context.Items.Add(new Item { Name = "two", Score = 4 });
            await context.SaveChangesAsync();
            var provider = new BaseEntityFrameworkCoreProvider<Item>(context);

            var result = await provider.DistinctAsync(
                new Query<Item, string>(
                    null,
                    item => item.Name,
                    [new QueryOrder<Item, int>(item => item.Score, descending: true)]),
                CancellationToken.None);

            Assert.Equal(["two", "three", "one"], result);
        }
    }

    [Fact]
    public async Task DistinctAsyncAppliesPaginationAfterDistinctValues()
    {
        var (connection, context) = CreateContext();
        await using (connection)
        await using (context)
        {
            context.Items.Add(new Item { Name = "duplicate-score", Score = 3 });
            await context.SaveChangesAsync();
            var provider = new BaseEntityFrameworkCoreProvider<Item>(context);

            var result = await provider.DistinctAsync(
                new Query<Item, int>(
                    null,
                    item => item.Score,
                    [new QueryOrder<Item, int>(item => item.Score, descending: true)],
                    limit: 2),
                CancellationToken.None);

            Assert.Equal([3, 2], result);
        }
    }

    [Fact]
    public async Task ProviderExecutesSingleOperationsWithoutTracking()
    {
        var (connection, context) = CreateContext();
        await using (connection)
        await using (context)
        {
            var provider = new BaseEntityFrameworkCoreProvider<Item>(context);
            var query = new Query<Item>(item => item.Score == 2);
            var projectedQuery = new Query<Item, string>(item => item.Score == 2, item => item.Name);

            Assert.Equal(3, (await provider.ToArrayAsync(CancellationToken.None)).Length);
            Assert.NotNull(await provider.FirstOrDefaultAsync(CancellationToken.None));
            await Assert.ThrowsAsync<InvalidOperationException>(() => provider.SingleOrDefaultAsync(CancellationToken.None).AsTask());
            Assert.True(await provider.AnyAsync(CancellationToken.None));
            Assert.Equal("two", (await provider.SingleAsync(query, CancellationToken.None)).Name);
            Assert.Equal("two", await provider.SingleAsync(projectedQuery, CancellationToken.None));
            await Assert.ThrowsAsync<InvalidOperationException>(() => provider.SingleAsync(CancellationToken.None).AsTask());

            Assert.Empty(context.ChangeTracker.Entries());
            context.Items.RemoveRange(context.Items);
            await context.SaveChangesAsync();
            context.Items.Add(new Item { Name = "only", Score = 5 });
            await context.SaveChangesAsync();

            Assert.Equal("only", (await provider.SingleOrDefaultAsync(CancellationToken.None))!.Name);
            Assert.Equal("only", (await provider.SingleAsync(CancellationToken.None)).Name);
            Assert.NotSame(context.Items.Local.Single(), await provider.SingleAsync(CancellationToken.None));
            Assert.Single(context.ChangeTracker.Entries());
        }

    }

    private sealed class TrackingQuery : IQuery<Item>
    {
        public System.Linq.Expressions.Expression<Func<Item, bool>>? Predicate => null;
        public int? Limit => null;
        public int? Offset => null;
        public IReadOnlyList<IQueryOrder<Item>> Orderings => [];

        public IQueryable<Item> ApplyQuery(IQueryable<Item> source) =>
            source.AsTracking().Where(item => item.Id == 1);
    }

    [Fact]
    public async Task RepositoryNeverPersistsImplicitChangesToQueryResults()
    {
        var (connection, context) = CreateContext();
        await using (connection)
        await using (context)
        {
            var repository = new BaseEntityFrameworkCoreRepository<Item>(
                context, new EntityFrameworkCoreTransactionManager(context));
            var item = await repository.SingleAsync(new TrackingQuery(), CancellationToken.None);
            item.Name = "unsaved";
            var projected = await repository.SingleAsync(
                new Query<Item, Item>(row => row.Id == 1, row => row), CancellationToken.None);
            Assert.NotSame(item, projected);
            Assert.Equal("one", projected.Name);
            Assert.Empty(context.ChangeTracker.Entries());

            var added = new Item { Name = "four" };
            await repository.AddAsync(added, CancellationToken.None);
            Assert.True(added.Id > 0);
            added.Name = "also unsaved";
            await repository.UpsertAsync(new Item { Name = "five" }, CancellationToken.None);

            Assert.Equal("one", (await repository.SingleAsync(row => row.Id == 1, CancellationToken.None)).Name);
            Assert.Equal("four", (await repository.SingleAsync(row => row.Id == added.Id, CancellationToken.None)).Name);
            Assert.Empty(context.ChangeTracker.Entries());
        }
    }

    [Fact]
    public async Task RepositorySupportsBatchAddUpdateAndDelete()
    {
        var (connection, context) = CreateContext();
        await using (connection)
        await using (context)
        {
            var repository = new BaseEntityFrameworkCoreRepository<Item>(
                context, new EntityFrameworkCoreTransactionManager(context));
            var added = new[]
            {
                new Item { Name = "four", Score = 4 },
                new Item { Name = "five", Score = 5 }
            };

            await repository.AddManyAsync(added, CancellationToken.None);
            Assert.Empty(context.ChangeTracker.Entries());
            Assert.Equal(5, await repository.CountAsync(CancellationToken.None));

            added[0].Name = "updated-four";
            added[1].Name = "updated-five";
            Assert.Equal(2, await repository.UpdateManyAsync(added, CancellationToken.None));
            Assert.Empty(context.ChangeTracker.Entries());
            Assert.Equal(new[] { "updated-four", "updated-five" }, await repository.ToArrayAsync(
                new Query<Item, string>(item => item.Score > 3, item => item.Name,
                    new[] { new QueryOrder<Item, int>(item => item.Score) }), CancellationToken.None));

            var deleted = await repository.DeleteManyAsync(
                new Query<Item>(item => item.Score > 3), CancellationToken.None);
            Assert.Equal(2, deleted);
            Assert.Equal(3, await repository.CountAsync(CancellationToken.None));
        }

    }

    [Fact]
    public async Task RepositoryDeleteManyHonorsCustomQueryApplication()
    {
        var (connection, context) = CreateContext();
        await using (connection)
        await using (context)
        {
            var repository = new BaseEntityFrameworkCoreRepository<Item>(
                context,
                new EntityFrameworkCoreTransactionManager(context));

            Assert.Equal(
                1,
                await repository.DeleteManyAsync(
                    new ApplyFilteredQuery(),
                    CancellationToken.None));

            Assert.False(await repository.AnyAsync(
                item => item.Id == 1,
                CancellationToken.None));
            Assert.True(await repository.AnyAsync(
                item => item.Id == 2,
                CancellationToken.None));
        }
    }

    [Fact]
    public async Task RepositoryDeleteManyDetachesDeletedTrackedEntities()
    {
        var (connection, context) = CreateContext();
        await using (connection)
        await using (context)
        {
            var repository = new BaseEntityFrameworkCoreRepository<Item>(
                context,
                new EntityFrameworkCoreTransactionManager(context));
            var tracked = await context.Items.SingleAsync(
                item => item.Id == 1,
                CancellationToken.None);

            await repository.DeleteManyAsync(
                new Query<Item>(item => item.Id == tracked.Id),
                CancellationToken.None);

            Assert.Equal(EntityState.Detached, context.Entry(tracked).State);
            await repository.AddAsync(
                new Item { Id = 1, Name = "replacement", Score = 10 },
                CancellationToken.None);
            Assert.Equal(
                "replacement",
                (await repository.SingleAsync(
                    item => item.Id == 1,
                    CancellationToken.None)).Name);
        }
    }

    [Fact]
    public async Task RepositoryDeleteManyUsesDatabaseMatchesForTrackedEntities()
    {
        var (connection, context) = CreateContext();
        await using (connection)
        await using (context)
        {
            var repository = new BaseEntityFrameworkCoreRepository<Item>(
                context, new EntityFrameworkCoreTransactionManager(context));
            var tracked = await context.Items.SingleAsync(item => item.Id == 1, CancellationToken.None);
            var unrelated = await context.Items.SingleAsync(item => item.Id == 2, CancellationToken.None);
            var name = tracked.Name.ToUpperInvariant();

            var deleted = await repository.DeleteManyAsync(
                new Query<Item>(item => EF.Functions.Collate(item.Name, "NOCASE") == name),
                CancellationToken.None);

            Assert.Equal(1, deleted);
            Assert.Equal(EntityState.Detached, context.Entry(tracked).State);
            Assert.Equal(EntityState.Unchanged, context.Entry(unrelated).State);
        }
    }

    [Fact]
    public async Task RepositoryPreservesPendingStateWhenMutationFails()
    {
        var (connection, context) = CreateContext();
        await using (connection)
        await using (context)
        {
            var repository = new BaseEntityFrameworkCoreRepository<Item>(
                context,
                new EntityFrameworkCoreTransactionManager(context));
            var changed = await context.Items.SingleAsync(
                item => item.Id == 1,
                CancellationToken.None);
            changed.Name = "must-not-leak";
            Assert.Equal(
                "must-not-leak",
                context.Entry(changed).CurrentValues[nameof(Item.Name)]);

            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                repository.UpdateManyAsync(
                    [
                        new Item { Id = 2, Name = "updated-two", Score = 2 },
                        new Item { Id = 999, Name = "missing", Score = 9 }
                    ],
                    CancellationToken.None).AsTask());

            Assert.Equal(EntityState.Modified, context.Entry(changed).State);
            Assert.Equal("must-not-leak", changed.Name);
            await repository.AddAsync(
                new Item { Name = "accepted", Score = 4 },
                CancellationToken.None);

            context.ChangeTracker.Clear();
            Assert.Equal(
                "must-not-leak",
                (await repository.SingleAsync(
                    item => item.Id == 1,
                    CancellationToken.None)).Name);
        }
    }

    [Fact]
    public async Task RepositoryRestoresModifiedStateAfterFailedDelete()
    {
        var (connection, context) = CreateContext();
        await using (connection)
        await using (context)
        {
            var repository = new BaseEntityFrameworkCoreRepository<Item>(
                context,
                new EntityFrameworkCoreTransactionManager(context));
            var changed = await context.Items.SingleAsync(
                item => item.Id == 1,
                CancellationToken.None);
            changed.Name = "pending-caller-change";
            context.FailNextSave = true;

            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                repository.DeleteAsync(
                    new Query<Item>(item => item.Id == changed.Id),
                    CancellationToken.None).AsTask());

            Assert.Equal(EntityState.Modified, context.Entry(changed).State);
            Assert.Equal("pending-caller-change", changed.Name);
        }
    }

    [Fact]
    public async Task UpdateAndUpsertCountsExcludeUnrelatedPendingChanges()
    {
        var (connection, context) = CreateContext();
        await using (connection)
        await using (context)
        {
            var repository = new BaseEntityFrameworkCoreRepository<Item>(
                context, new EntityFrameworkCoreTransactionManager(context));
            var other = await context.Items.SingleAsync(item => item.Id == 3);
            var target = new Item { Id = 1, Name = "one", Score = 1 };

            other.Score++;
            Assert.Equal(0, await repository.UpdateAsync(target, CancellationToken.None));
            other.Score++;
            Assert.Equal(0, await repository.UpsertAsync(target, CancellationToken.None));
            other.Score++;
            target.Score++;
            Assert.Equal(1, await repository.UpdateManyAsync([target], CancellationToken.None));
            other.Score++;
            Assert.Equal(1, await repository.UpsertManyAsync([target, new Item { Name = "new" }], CancellationToken.None));
            context.ChangeTracker.Clear();
            Assert.Equal(7, (await context.Items.SingleAsync(item => item.Id == 3)).Score);
        }
    }

    [Fact]
    public async Task UpdateRejectsAnAttachedEntityMissingFromTheDatabase()
    {
        var (connection, context) = CreateContext();
        await using (connection)
        await using (context)
        {
            var repository = new BaseEntityFrameworkCoreRepository<Item>(
                context, new EntityFrameworkCoreTransactionManager(context));
            var missing = new Item { Id = 999, Name = "missing" };
            context.Attach(missing);
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                repository.UpdateAsync(missing, CancellationToken.None).AsTask());
        }
    }

    [Fact]
    public async Task RepositoryUpdatesDetachedEntitiesWithoutForcingUnchangedRows()
    {
        var (connection, context) = CreateContext();
        await using (connection)
        await using (context)
        {
            var repository = new BaseEntityFrameworkCoreRepository<Item>(
                context, new EntityFrameworkCoreTransactionManager(context));
            var provider = new BaseEntityFrameworkCoreProvider<Item>(context);
            var detached = (await provider.SingleAsync(
                item => item.Id == 1,
                CancellationToken.None));

            context.ChangeTracker.Clear();

            Assert.Equal(0, await repository.UpdateAsync(detached, CancellationToken.None));
            detached.Name = "updated-one";
            Assert.Equal(1, await repository.UpdateAsync(detached, CancellationToken.None));
            Assert.Equal(
                "updated-one",
                (await provider.SingleAsync(
                    item => item.Id == 1,
                    CancellationToken.None)).Name);
            Assert.Empty(context.ChangeTracker.Entries());
        }
    }

    [Fact]
    public async Task RepositoryUpdateRejectsMissingDetachedEntity()
    {
        var (connection, context) = CreateContext();
        await using (connection)
        await using (context)
        {
            var repository = new BaseEntityFrameworkCoreRepository<Item>(
                context, new EntityFrameworkCoreTransactionManager(context));

            var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                repository.UpdateAsync(
                    new Item { Id = 999, Name = "missing", Score = 1 },
                    CancellationToken.None).AsTask());

            Assert.Contains("does not exist", exception.Message);
        }
    }

    [Fact]
    public async Task RepositoryUpsertsDetachedUnchangedEntityWithoutForcingAWrite()
    {
        var (connection, context) = CreateContext();
        await using (connection)
        await using (context)
        {
            var repository = new BaseEntityFrameworkCoreRepository<Item>(
                context, new EntityFrameworkCoreTransactionManager(context));
            var detached = new Item { Id = 1, Name = "one", Score = 1 };

            Assert.Equal(0, await repository.UpsertAsync(detached, CancellationToken.None));
            detached.Score = 10;
            Assert.Equal(1, await repository.UpsertAsync(detached, CancellationToken.None));
            Assert.Empty(context.ChangeTracker.Entries());
        }
    }

    [Fact]
    public async Task RepositoryDeletesDetachedRowUsingItsShadowCompositeKey()
    {
        var (connection, context) = CreateContext();
        await using (connection)
        await using (context)
        {
            foreach (var tenant in new[] { 0, 7 })
            {
                var item = new ShadowItem { Code = "one", Name = $"tenant-{tenant}" };
                context.Entry(item).Property("TenantId").CurrentValue = tenant;
                context.Add(item);
            }

            await context.SaveChangesAsync();
            context.ChangeTracker.Clear();
            var repository = new BaseEntityFrameworkCoreRepository<ShadowItem>(
                context, new EntityFrameworkCoreTransactionManager(context));

            Assert.Equal(1, await repository.DeleteAsync(row => row.Name == "tenant-7", CancellationToken.None));
            Assert.Equal("tenant-0", (await repository.SingleAsync(CancellationToken.None)).Name);
            Assert.Empty(context.ChangeTracker.Entries());
        }
    }

    [Fact]
    public async Task RepositoryUpsertsTrackedEntityWithShadowCompositeKey()
    {
        var (connection, context) = CreateContext();
        await using (connection)
        await using (context)
        {
            var entity = new ShadowItem { Code = "one", Name = "original" };
            context.Add(entity);
            context.Entry(entity).Property("TenantId").CurrentValue = 7;
            await context.SaveChangesAsync();

            var repository = new BaseEntityFrameworkCoreRepository<ShadowItem>(
                context, new EntityFrameworkCoreTransactionManager(context));
            entity.Name = "updated";

            Assert.Equal(1, await repository.UpsertAsync(entity, CancellationToken.None));
            Assert.Equal(
                "updated",
                (await context.ShadowItems.SingleAsync(
                    item => item.Code == "one")).Name);
        }
    }

    [Fact]
    public async Task RepositoryUpsertsAndHonorsDeletePaging()
    {
        var (connection, context) = CreateContext();
        await using (connection)
        await using (context)
        {
            var repository = new BaseEntityFrameworkCoreRepository<Item>(
                context, new EntityFrameworkCoreTransactionManager(context));

            Assert.Equal(
                1,
                await repository.UpsertAsync(
                    new Item { Id = 1, Name = "updated-one", Score = 1 },
                    CancellationToken.None));
            Assert.Equal(
                1,
                await repository.UpsertAsync(
                    new Item { Name = "four", Score = 4 },
                    CancellationToken.None));
            Assert.Equal(4, await repository.CountAsync(CancellationToken.None));
            Assert.Equal(
                "updated-one",
                (await repository.SingleAsync(
                    item => item.Id == 1,
                    CancellationToken.None)).Name);

            Assert.Equal(
                2,
                await repository.DeleteManyAsync(
                    new Query<Item>(
                        item => item.Score > 0,
                        [new QueryOrder<Item, int>(
                            item => item.Score,
                            descending: true)],
                        limit: 2),
                    CancellationToken.None));
            Assert.Equal(
                new[] { 1, 2 },
                (await repository.ToArrayAsync(CancellationToken.None))
                    .Select(item => item.Score)
                    .Order()
                    .ToArray());
        }
    }

    [Fact]
    public async Task CountIgnoresOrderingAndPagination()
    {
        var (connection, context) = CreateContext();
        await using (connection)
        await using (context)
        {
            var provider = new BaseEntityFrameworkCoreProvider<Item>(context);
            var query = new Query<Item>(
                item => item.Score > 0,
                [new QueryOrder<Item, int>(item => item.Score)],
                limit: 1,
                offset: 1);
            var projected = new Query<Item, string>(
                item => item.Score > 0,
                item => item.Name,
                limit: 1,
                offset: 1);

            Assert.Equal(3, await provider.CountAsync(query, CancellationToken.None));
            Assert.Equal(3, await provider.CountAsync(projected, CancellationToken.None));
        }
    }

    [Fact]
    public async Task ProviderRejectsProjectedQueryWithoutSelector()
    {
        var (connection, context) = CreateContext();
        await using (connection)
        await using (context)
        {
            var provider = new BaseEntityFrameworkCoreProvider<Item>(context);

            await Assert.ThrowsAsync<ArgumentNullException>(() =>
                provider.FirstOrDefaultAsync(new NullSelectorQuery(), CancellationToken.None).AsTask());
        }
    }

    [Fact]
    public async Task ProviderRejectsNullProjectedQuery()
    {
        var (connection, context) = CreateContext();
        await using (connection)
        await using (context)
        {
            var provider = new BaseEntityFrameworkCoreProvider<Item>(context);

            await Assert.ThrowsAsync<ArgumentNullException>(() =>
                provider.FirstOrDefaultAsync<string>(null!, CancellationToken.None).AsTask());
        }
    }

    [Fact]
    public async Task RepositoryDeleteReturnsOnlyDeletedEntityCount()
    {
        var (connection, context) = CreateContext();
        await using (connection)
        await using (context)
        {
            var repository = new BaseEntityFrameworkCoreRepository<Item>(
                context, new EntityFrameworkCoreTransactionManager(context));
            context.Items.Single(item => item.Id == 2).Name = "unrelated-change";

            Assert.Equal(
                1,
                await repository.DeleteAsync(
                    new Query<Item>(item => item.Id == 1),
                    CancellationToken.None));
            Assert.Equal(
                "unrelated-change",
                (await context.Items.SingleAsync(item => item.Id == 2)).Name);
        }
    }

    [Fact]
    public async Task RepositoryRejectsUpdatingAddedEntity()
    {
        var (connection, context) = CreateContext();
        await using (connection)
        await using (context)
        {
            var repository = new BaseEntityFrameworkCoreRepository<Item>(
                context, new EntityFrameworkCoreTransactionManager(context));
            var added = new Item { Name = "not-persisted", Score = 10 };
            context.Items.Add(added);

            var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                repository.UpdateAsync(added, CancellationToken.None).AsTask());

            Assert.Contains(nameof(EntityState.Added), exception.Message);
        }
    }

    [Fact]
    public async Task RepositoryRejectsAddedUpdateBeforeStartingATransaction()
    {
        var (connection, context) = CreateContext();
        await using (connection)
        await using (context)
        {
            var manager = new EntityFrameworkCoreTransactionManager(context);
            var repository = new BaseEntityFrameworkCoreRepository<Item>(
                context,
                manager,
                new EntityFrameworkCoreOptions
                {
                    StartTransactionsBeforeAnyModification = true
                });
            var added = new Item { Name = "not-persisted", Score = 10 };
            context.Items.Add(added);

            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                repository.UpdateAsync(added, CancellationToken.None).AsTask());

            Assert.False(manager.IsTransactionStarted);
        }
    }

    [Fact]
    public async Task CancellationDuringSaveRollsBackEarlierWrites()
    {
        var (connection, context) = CreateContext();
        await using (connection)
        await using (context)
        {
            var manager = new EntityFrameworkCoreTransactionManager(context);
            var repository = new BaseEntityFrameworkCoreRepository<Item>(context, manager);
            await manager.BeginTransactionIfNotExistsAsync(CancellationToken.None);
            await repository.AddAsync(new Item { Name = "pending" }, CancellationToken.None);

            using var cancellation = new CancellationTokenSource();
            context.SavingChanges += (_, _) => cancellation.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                repository.UpsertAsync(new Item { Name = "cancelled" }, cancellation.Token).AsTask());

            Assert.False(manager.IsTransactionStarted);
            Assert.Empty(context.ChangeTracker.Entries());
            Assert.Equal(3, await context.Items.CountAsync());
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task FailedBatchAbortsTheOuterTransactionRegardlessOfSavepoints(bool useSavepoints)
    {
        var (connection, context) = CreateContext();
        await using (connection)
        await using (context)
        {
            context.Database.AutoSavepointsEnabled = useSavepoints;
            var manager = new EntityFrameworkCoreTransactionManager(context);
            var repository = new BaseEntityFrameworkCoreRepository<Item>(context, manager);
            await manager.BeginTransactionIfNotExistsAsync(CancellationToken.None);
            await repository.AddAsync(new Item { Name = "pending" }, CancellationToken.None);

            context.FailNextSave = true;
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                repository.AddManyAsync([new Item { Name = "failed" }], CancellationToken.None).AsTask());

            Assert.False(manager.IsTransactionStarted);
            Assert.Empty(context.ChangeTracker.Entries());
            Assert.Equal(3, await context.Items.CountAsync());
        }
    }

    [Fact]
    public async Task AutomaticBatchTransactionRemainsOpenOnSuccessAndRollsBackOnFailure()
    {
        var (connection, context) = CreateContext();
        await using (connection)
        await using (context)
        {
            var manager = new EntityFrameworkCoreTransactionManager(context);
            var repository = new BaseEntityFrameworkCoreRepository<Item>(
                context, manager, new EntityFrameworkCoreOptions { StartTransactionsBeforeAnyModification = true });

            await repository.AddManyAsync([new Item { Name = "pending" }], CancellationToken.None);
            Assert.True(manager.IsTransactionStarted);
            await manager.RollbackTransactionIfExistsAsync();
            Assert.Equal(3, await context.Items.CountAsync());

            context.FailNextSave = true;
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                repository.AddManyAsync([new Item { Name = "failed" }], CancellationToken.None).AsTask());
            Assert.False(manager.IsTransactionStarted);
            Assert.Equal(3, await context.Items.CountAsync());
        }
    }

    [Fact]
    public async Task RepositoryStartsTransactionWhenConfigured()
    {
        var (connection, context) = CreateContext();
        await using (connection)
        await using (context)
        {
            var manager = new EntityFrameworkCoreTransactionManager(context);
            var repository = new BaseEntityFrameworkCoreRepository<Item>(
                context,
                manager,
                new EntityFrameworkCoreOptions
                {
                    StartTransactionsBeforeAnyModification = true
                });

            await repository.AddAsync(new Item { Name = "transactional", Score = 6 }, CancellationToken.None);

            Assert.True(manager.IsTransactionStarted);
            await manager.RollbackTransactionIfExistsAsync();
            Assert.Null(await repository.FirstOrDefaultAsync(
                new Query<Item>(item => item.Name == "transactional"), CancellationToken.None));
        }
    }

    [Fact]
    public async Task RepositoryRejectsEmptyBatchesBeforeStartingATransaction()
    {
        var (connection, context) = CreateContext();
        await using (connection)
        await using (context)
        {
            var manager = new EntityFrameworkCoreTransactionManager(context);
            var repository = new BaseEntityFrameworkCoreRepository<Item>(
                context,
                manager,
                new EntityFrameworkCoreOptions
                {
                    StartTransactionsBeforeAnyModification = true
                });

            await Assert.ThrowsAsync<ArgumentException>(() =>
                repository.AddManyAsync([], CancellationToken.None).AsTask());
            await Assert.ThrowsAsync<ArgumentException>(() =>
                repository.UpdateManyAsync([], CancellationToken.None).AsTask());
            await Assert.ThrowsAsync<ArgumentException>(() =>
                repository.UpsertManyAsync([], CancellationToken.None).AsTask());
            Assert.False(manager.IsTransactionStarted);
        }
    }

    [Fact]
    public async Task RepositoryRejectsNullAddBeforeStartingATransaction()
    {
        var (connection, context) = CreateContext();
        await using (connection)
        await using (context)
        {
            var manager = new EntityFrameworkCoreTransactionManager(context);
            var repository = new BaseEntityFrameworkCoreRepository<Item>(
                context,
                manager,
                new EntityFrameworkCoreOptions
                {
                    StartTransactionsBeforeAnyModification = true
                });

            await Assert.ThrowsAsync<ArgumentNullException>(() =>
                repository.AddAsync(null!, CancellationToken.None).AsTask());

            Assert.False(manager.IsTransactionStarted);
        }
    }

    [Fact]
    public async Task RepositoryDoesNotPersistMutationsFromACancelledOperations()
    {
        var (connection, context) = CreateContext();
        await using (connection)
        await using (context)
        {
            var repository = new BaseEntityFrameworkCoreRepository<Item>(
                context,
                new EntityFrameworkCoreTransactionManager(context));
            using var cancellation = new CancellationTokenSource();
            cancellation.Cancel();

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                repository.AddAsync(
                    new Item { Name = "cancelled", Score = 40 },
                    cancellation.Token).AsTask());
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                repository.AddManyAsync(
                    [
                        new Item { Name = "cancelled-many-1", Score = 42 },
                        new Item { Name = "cancelled-many-2", Score = 43 }
                    ],
                    cancellation.Token).AsTask());

            var updated = await repository.SingleAsync(
                item => item.Id == 1,
                CancellationToken.None);
            updated.Name = "cancelled-update";
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                repository.UpdateAsync(updated, cancellation.Token).AsTask());

            Assert.Equal(EntityState.Detached, context.Entry(updated).State);
            Assert.Equal("cancelled-update", updated.Name);
            await repository.AddAsync(
                new Item { Name = "accepted", Score = 41 },
                CancellationToken.None);

            Assert.False(await repository.AnyAsync(
                item => item.Name == "cancelled",
                CancellationToken.None));
            Assert.False(await repository.AnyAsync(
                item => item.Name.StartsWith("cancelled-many-"),
                CancellationToken.None));
            Assert.Equal(
                "one",
                (await repository.SingleAsync(
                    item => item.Id == 1,
                    CancellationToken.None)).Name);
        }
    }

    [Fact]
    public async Task RepositoryAddsUpdatesAndDeletesWithinTransactions()
    {
        var (connection, context) = CreateContext();
        await using (connection)
        await using (context)
        {
            var manager = new EntityFrameworkCoreTransactionManager(context);
            var repository = new BaseEntityFrameworkCoreRepository<Item>(
                context,
                manager,
                new EntityFrameworkCoreOptions
                {
                    StartTransactionsBeforeAnyModification = true
                });
            var item = new Item { Name = "new", Score = 4 };

            await repository.AddAsync(item, CancellationToken.None);
            Assert.True(manager.IsTransactionStarted);
            await manager.CommitTransactionIfExistsAsync(CancellationToken.None);
            Assert.NotEqual(0, item.Id);

            item.Name = "updated";
            Assert.Equal(1, await repository.UpdateAsync(item, CancellationToken.None));
            await manager.CommitTransactionIfExistsAsync(CancellationToken.None);
            Assert.Equal("updated", (await repository.FirstOrDefaultAsync(new Query<Item>(x => x.Id == item.Id), CancellationToken.None))!.Name);

            Assert.Equal(1, await repository.DeleteAsync(new Query<Item>(x => x.Id == item.Id), CancellationToken.None));
            await manager.CommitTransactionIfExistsAsync(CancellationToken.None);
            Assert.Null(await repository.FirstOrDefaultAsync(new Query<Item>(x => x.Id == item.Id), CancellationToken.None));
        }
    }

    [Fact]
    public async Task DeleteManyWithNullPredicateRemovesAllEntities()
    {
        var (connection, context) = CreateContext();
        await using (connection)
        await using (context)
        {
            var repository = new BaseEntityFrameworkCoreRepository<Item>(
                context, new EntityFrameworkCoreTransactionManager(context));

            Assert.Equal(3, await repository.DeleteManyAsync(predicate: null, cancellationToken: CancellationToken.None));
            Assert.False(await context.Items.AnyAsync());
        }
    }

    [Fact]
    public async Task DeleteWithNullPredicateRemovesTheOnlyRemainingEntity()
    {
        var (connection, context) = CreateContext();
        await using (connection)
        await using (context)
        {
            var repository = new BaseEntityFrameworkCoreRepository<Item>(
                context, new EntityFrameworkCoreTransactionManager(context));

            Assert.Equal(1, await repository.DeleteAsync(item => item.Score == 1, CancellationToken.None));
            Assert.Equal(1, await repository.DeleteAsync(item => item.Score == 2, CancellationToken.None));
            Assert.Equal(1, await repository.DeleteAsync(predicate: null, cancellationToken: CancellationToken.None));
            Assert.False(await context.Items.AnyAsync());
        }
    }

    [Fact]
    public async Task RepositoryDeleteThrowsWhenEntityIsMissing()
    {
        var (connection, context) = CreateContext();
        await using (connection)
        await using (context)
        {
            var repository = new BaseEntityFrameworkCoreRepository<Item>(
                context, new EntityFrameworkCoreTransactionManager(context));

            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                repository.DeleteAsync(new Query<Item>(item => item.Id == 999), CancellationToken.None).AsTask());
        }
    }

    [Fact]
    public async Task TransactionManagerHandlesMissingAndActiveTransactions()
    {
        var (connection, context) = CreateContext();
        await using (connection)
        await using (context)
        {
            var manager = new EntityFrameworkCoreTransactionManager(context);
            await manager.CommitTransactionIfExistsAsync(CancellationToken.None);
            await manager.RollbackTransactionIfExistsAsync();
            Assert.False(manager.IsTransactionStarted);

            await manager.BeginTransactionIfNotExistsAsync(CancellationToken.None);
            await manager.BeginTransactionIfNotExistsAsync(CancellationToken.None);
            Assert.True(manager.IsTransactionStarted);
            await manager.RollbackTransactionIfExistsAsync();
            Assert.False(manager.IsTransactionStarted);
        }
    }

    [Fact]
    public async Task TransactionRollbackClearsStaleTrackedState()
    {
        var (connection, context) = CreateContext();
        await using (connection)
        await using (context)
        {
            var manager = new EntityFrameworkCoreTransactionManager(context);
            var repository = new BaseEntityFrameworkCoreRepository<Item>(context, manager);
            var item = await repository.SingleAsync(
                entity => entity.Id == 1,
                CancellationToken.None);

            await manager.BeginTransactionIfNotExistsAsync(CancellationToken.None);
            item.Name = "rolled-back";
            await repository.UpdateAsync(item, CancellationToken.None);
            await manager.RollbackTransactionIfExistsAsync();

            var reloaded = await repository.SingleAsync(
                entity => entity.Id == 1,
                CancellationToken.None);
            Assert.Equal("one", reloaded.Name);
        }
    }

    [Fact]
    public void DependencyInjectionRegistersProviderRepositoryAndTransactionManager()
    {
        var services = new ServiceCollection();
        services.AddRepoStackEntityFrameworkCore();

        Assert.Contains(services, descriptor => descriptor.ServiceType == typeof(IProvider<>));
        Assert.Contains(services, descriptor => descriptor.ServiceType == typeof(IRepository<>));
        Assert.Contains(services, descriptor => descriptor.ServiceType == typeof(ITransactionManager));
    }

    [Fact]
    public void DependencyInjectionConfiguresTransactionSettingAndLifetimes()
    {
        var services = new ServiceCollection();
        var returnedServices = services.AddRepoStackEntityFrameworkCore(true);

        Assert.Same(services, returnedServices);
        Assert.True(services.BuildServiceProvider()
            .GetRequiredService<EntityFrameworkCoreOptions>()
            .StartTransactionsBeforeAnyModification);
        Assert.Equal(ServiceLifetime.Transient, services.Single(x => x.ServiceType == typeof(IProvider<>)).Lifetime);
        Assert.Equal(ServiceLifetime.Transient, services.Single(x => x.ServiceType == typeof(IRepository<>)).Lifetime);
        Assert.Equal(ServiceLifetime.Scoped, services.Single(x => x.ServiceType == typeof(ITransactionManager)).Lifetime);
    }

    [Fact]
    public void DependencyInjectionResolvesServicesWithRegisteredDbContext()
    {
        var services = new ServiceCollection()
            .AddDbContext<TestDbContext>(options =>
                options.UseSqlite("Data Source=:memory:"))
            .AddRepoStackEntityFrameworkCore<TestDbContext>();
        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();

        Assert.IsType<TestDbContext>(
            scope.ServiceProvider.GetRequiredService<DbContext>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<IProvider<Item>>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<IRepository<Item>>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<ITransactionManager>());
    }

    [Fact]
    public void DependencyInjectionKeepsTransactionSettingsPerContainer()
    {
        var transactionalServices = new ServiceCollection()
            .AddRepoStackEntityFrameworkCore(true);
        var nonTransactionalServices = new ServiceCollection()
            .AddRepoStackEntityFrameworkCore();

        using var transactionalProvider = transactionalServices.BuildServiceProvider();
        using var nonTransactionalProvider = nonTransactionalServices.BuildServiceProvider();

        Assert.True(transactionalProvider
            .GetRequiredService<EntityFrameworkCoreOptions>()
            .StartTransactionsBeforeAnyModification);
        Assert.False(nonTransactionalProvider
            .GetRequiredService<EntityFrameworkCoreOptions>()
            .StartTransactionsBeforeAnyModification);
    }
}
