using Xunit;

namespace RepoStack.Tests;

public sealed class QueryExtensionsTests
{
    private readonly IQueryable<int> source = new[] { 5, 2, 1, 4, 3 }.AsQueryable();

    [Fact]
    public void AppliesFilterOrderAndPageBeforeProjection()
    {
        var query = new Query<int, string>(x => x < 5, x => $"item-{x}",
            [new QueryOrder<int, int>(x => x % 2, true), new QueryOrder<int, int>(x => x)], 2, 1);
        Assert.Equal(["item-3", "item-2"], source.ApplyQuery(query));
    }

    [Fact]
    public void SecondaryDescendingSortPreservesPrimaryGroups()
    {
        var query = new Query<int>(orderings:
            [new QueryOrder<int, int>(x => x % 2), new QueryOrder<int, int>(x => x, true)]);
        Assert.Equal([4, 2, 5, 3, 1], source.ApplyQuery(query));
    }

    [Fact]
    public void CanSkipOrTakeIndependentlyWithoutImplicitOrdering()
    {
        Assert.Same(source, source.ApplyQuery(new Query<int>()));
        Assert.Equal([1, 4, 3], source.ApplyPaging(2, null));
        Assert.Equal([5, 2], source.ApplyPaging(null, 2));
    }

    [Fact]
    public void FilterRequiresSourceAndQuery()
    {
        Assert.Throws<ArgumentNullException>("source", () => QueryExtensions.ApplyFilter(null!, new Query<int>()));
        Assert.Throws<ArgumentNullException>("query", () => source.ApplyFilter(null!));
    }
}
