using Microsoft.EntityFrameworkCore;
using Xunit;

namespace RepoStack.EntityFrameworkCore.Tests;

public sealed class EntityFrameworkCoreProviderTests
{
    private static readonly QueryOrder<Item, int> Descending = new(x => x.Id, true);

    [Fact]
    public async Task CountIgnoresPagingWhileAnyTestsTheSelectedPage()
    {
        await using var db = new TestContext();
        await db.SeedAsync();
        var provider = db.Provider;
        var rows = new Query<Item>(x => x.Name == "C", limit: 1, offset: 2);
        var names = new Query<Item, string>(x => x.Name == "C", x => x.Name, limit: 1, offset: 2);

        Assert.Equal(4, await provider.CountAsync(default(CancellationToken)));
        Assert.Equal(4, await provider.CountAsync(new Query<Item, int>(null, x => x.Id), default));
        Assert.Equal(2, await provider.CountAsync(rows, default));
        Assert.Equal(2, await provider.CountAsync(names, default));
        Assert.False(await provider.AnyAsync(rows, default));
        Assert.False(await provider.AnyAsync(names, default));
        Assert.True(await provider.AnyAsync(x => x.Id == 1, default));
    }

    [Fact]
    public async Task FirstUsesOrderingAndFilterButIgnoresOffset()
    {
        await using var db = new TestContext();
        await db.SeedAsync();
        var provider = db.Provider;
        var rows = new Query<Item>(x => x.Id < 4, [Descending], offset: 1);
        var ids = new Query<Item, int>(x => x.Id < 4, x => x.Id, [Descending], offset: 1);

        Assert.Equal(1, (await provider.FirstAsync(default)).Id);
        Assert.Equal(1, (await provider.FirstOrDefaultAsync(default))?.Id);
        Assert.Equal(3, (await provider.FirstAsync(rows, default)).Id);
        Assert.Equal(3, (await provider.FirstOrDefaultAsync(rows, default))?.Id);
        Assert.Equal(3, await provider.FirstAsync(ids, default));
        Assert.Equal(3, await provider.FirstOrDefaultAsync(ids, default));
        Assert.Empty(db.ChangeTracker.Entries());
    }

    [Fact]
    public async Task SingleUsesAllMatchesAndDefaultHandlesEmptySelections()
    {
        await using var db = new TestContext();
        await db.SeedAsync();
        var provider = db.Provider;
        Assert.Equal("A", (await provider.SingleAsync(x => x.Id == 2, default)).Name);
        Assert.Equal("B", await provider.SingleAsync(x => x.Id == 4, x => x.Name, default));
        Assert.Null(await provider.SingleOrDefaultAsync(x => x.Id < 0, default));
        Assert.Null(await provider.FirstOrDefaultAsync(x => x.Id < 0, default));
        Assert.Equal(0, await provider.SingleOrDefaultAsync(x => x.Id < 0, x => x.Id, default));
        Assert.Null(await provider.FirstOrDefaultAsync(x => x.Id < 0, x => x.Name, default));
        await db.Items.Where(x => x.Id != 3).ExecuteDeleteAsync();
        Assert.Equal(3, (await provider.SingleAsync(default)).Id);
        Assert.Equal(3, (await provider.SingleOrDefaultAsync(default))?.Id);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task LimitCannotMakeMultipleMatchesUnique(bool orDefault)
    {
        await using var db = new TestContext();
        await db.SeedAsync();
        var query = new Query<Item>(x => x.Name == "C", limit: 1);
        await Assert.ThrowsAsync<InvalidOperationException>(async () =>
        {
            if (orDefault)
            {
                await db.Provider.SingleOrDefaultAsync(query, default);
            }
            else
            {
                await db.Provider.SingleAsync(query, default);
            }
        });
    }

    [Fact]
    public async Task ArrayQueriesFilterOrderAndPageBeforeSelecting()
    {
        await using var db = new TestContext();
        await db.SeedAsync();
        var rows = await db.Provider.ToArrayAsync(x => x.Id < 4, Descending, 2, 1, default);
        Assert.Equal([2, 1], rows.Select(x => x.Id));
        Assert.Equal(["C", "A"], await db.Provider.ToArrayAsync(x => x.Id < 4, x => x.Name, Descending, 2, 0, default));
        Assert.Empty(db.ChangeTracker.Entries());
    }

    [Fact]
    public async Task DistinctPagesFirstOccurrencesInSourceOrder()
    {
        await using var db = new TestContext();
        await db.SeedAsync();
        var provider = db.Provider;
        Assert.Equal(["C", "A", "B"], await provider.DistinctAsync(null, x => x.Name, default));
        Assert.Equal(["C", "A"], await provider.DistinctAsync(null, x => x.Name, Descending, 2, 1, default));
        Assert.Equal(["B"], await provider.DistinctAsync(null, x => x.Name, new QueryOrder<Item, int>(x => x.Id), 1, 2, default));
        var rows = await provider.DistinctAsync(new Query<Item>(x => x.Id > 1, [Descending], 2, 1), default);
        Assert.Equal([3, 2], rows.Select(x => x.Id));
    }

    [Fact]
    public async Task AggregatesUsePageAndReturnNullForEmptySelection()
    {
        await using var db = new TestContext();
        await db.SeedAsync();
        var provider = db.Provider;
        var page = new Query<Item>(limit: 2, offset: 1);
        Assert.Equal(2, await provider.MinAsync(x => x.Id, page, default));
        Assert.Equal(3, await provider.MaxAsync(x => x.Id, page, default));
        Assert.Equal("A", await provider.MinAsync(x => x.Name, page, default));
        Assert.Equal("C", await provider.MaxAsync(x => x.Name, page, default));
        var empty = new Query<Item>(offset: 4);
        Assert.Null(await provider.MinAsync(x => x.Id, empty, default));
        Assert.Null(await provider.MaxAsync(x => x.Id, empty, default));
        Assert.Null(await provider.MinAsync(x => x.Name, empty, default));
        Assert.Null(await provider.MaxAsync(x => x.Name, empty, default));
    }

    [Fact]
    public async Task UsesEveryCompositeKeyColumnAndSupportsKeylessSources()
    {
        await using var db = new TestContext();
        await db.SeedAsync();
        db.AddRange(new Pair(2, 1), new Pair(1, 2), new Pair(1, 1));
        await db.SaveChangesAsync();
        var pairs = new EntityFrameworkCoreProvider<Pair>(db);
        Assert.Equal([new Pair(1, 1), new Pair(1, 2), new Pair(2, 1)], await pairs.ToArrayAsync(default));
        var page = new Query<Pair>(orderings: [new QueryOrder<Pair, int>(x => x.Group, descending: true)], limit: 2);
        Assert.Equal([new Pair(2, 1), new Pair(1, 1)], await pairs.ToArrayAsync(page, default));

        var labels = new EntityFrameworkCoreProvider<Label>(db);
        Assert.Equal([new Label("C"), new Label("C")], await labels.ToArrayAsync(x => x.Name == "C", default));
        var byName = new Query<Label>(orderings: [new QueryOrder<Label, string>(x => x.Name)]);
        Assert.Equal(new Label("A"), await labels.FirstAsync(byName, default));
    }
}
