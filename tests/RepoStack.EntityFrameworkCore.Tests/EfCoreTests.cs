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
        return (connection, context);
    }

    [Fact]
    public async Task ProviderSupportsUnspecifiedQueriesAndNoTracking()
    {
        var (connection, context) = CreateContext();
        await using (connection)
        await using (context)
        {
            context.ChangeTracker.Clear();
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
    public async Task ProviderExecutesSingleOperationsAndCanTrackEntities()
    {
        var (connection, context) = CreateContext();
        await using (connection)
        await using (context)
        {
            var provider = new BaseEntityFrameworkCoreProvider<Item>(context, useAsNoTracing: false);
            var query = new Query<Item>(item => item.Score == 2);
            var projectedQuery = new Query<Item, string>(item => item.Score == 2, item => item.Name);

            Assert.Equal(3, (await provider.ToArrayAsync(CancellationToken.None)).Length);
            Assert.NotNull(await provider.FirstOrDefaultAsync(CancellationToken.None));
            await Assert.ThrowsAsync<InvalidOperationException>(() => provider.SingleOrDefaultAsync(CancellationToken.None).AsTask());
            Assert.True(await provider.AnyAsync(CancellationToken.None));
            Assert.Equal("two", (await provider.SingleAsync(query, CancellationToken.None)).Name);
            Assert.Equal("two", await provider.SingleAsync(projectedQuery, CancellationToken.None));
            await Assert.ThrowsAsync<InvalidOperationException>(() => provider.SingleAsync(CancellationToken.None).AsTask());

            context.Items.RemoveRange(context.Items);
            await context.SaveChangesAsync();
            context.Items.Add(new Item { Name = "only", Score = 5 });
            await context.SaveChangesAsync();

            Assert.Equal("only", (await provider.SingleOrDefaultAsync(CancellationToken.None))!.Name);
            Assert.Equal("only", (await provider.SingleAsync(CancellationToken.None)).Name);
            var noTrackingProvider = new BaseEntityFrameworkCoreProvider<Item>(context);
            Assert.Equal("only", (await noTrackingProvider.SingleAsync(CancellationToken.None)).Name);
            Assert.NotEmpty(context.ChangeTracker.Entries());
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
            Assert.Equal(5, await repository.CountAsync(CancellationToken.None));

            added[0].Name = "updated-four";
            added[1].Name = "updated-five";
            Assert.Equal(2, await repository.UpdateManyAsync(added, CancellationToken.None));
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
            var tracked = await repository.SingleAsync(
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
            var tracked = await repository.SingleAsync(item => item.Id == 1, CancellationToken.None);
            var unrelated = await repository.SingleAsync(item => item.Id == 2, CancellationToken.None);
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
            var changed = await repository.SingleAsync(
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
            var changed = await repository.SingleAsync(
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
            Assert.DoesNotContain(
                context.ChangeTracker.Entries<Item>(),
                entry => ReferenceEquals(entry.Entity, detached));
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
            Assert.DoesNotContain(
                context.ChangeTracker.Entries<Item>(),
                entry => ReferenceEquals(entry.Entity, detached));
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
