using Xunit;

namespace RepoStack.Tests;

public sealed class QueryTests
{
    [Fact]
    public void EmptyQueryHasNoRestrictions()
    {
        var query = new Query<int>();
        Assert.Null(query.Predicate);
        Assert.Null(query.Limit);
        Assert.Null(query.Offset);
        Assert.Empty(query.Orderings);
        Assert.Empty(new Query<int>(orderings: []).Orderings);
    }

    [Theory]
    [InlineData(-1, 0, "limit")]
    [InlineData(0, 0, "limit")]
    [InlineData(1, -1, "offset")]
    public void BothQueryTypesRejectInvalidPages(int limit, int offset, string parameter)
    {
        Assert.Throws<ArgumentOutOfRangeException>(parameter, () => new Query<int>(limit: limit, offset: offset));
        Assert.Throws<ArgumentOutOfRangeException>(parameter,
            () => new Query<int, int>(null, x => x, limit: limit, offset: offset));
    }

    [Fact]
    public void SnapshotsOrderingsAndPreservesPageBoundaries()
    {
        var first = new QueryOrder<int, int>(x => x);
        IQueryOrder<int>[] orders = [first];
        var query = new Query<int, string>(x => x > 0, x => x.ToString(), orders, 1, 0);
        orders[0] = new QueryOrder<int, int>(x => -x);

        Assert.Same(first, Assert.Single(query.Orderings));
        Assert.Throws<NotSupportedException>(() => ((IList<IQueryOrder<int>>)query.Orderings)[0] = orders[0]);
        Assert.Equal(1, query.Limit);
        Assert.Equal(0, query.Offset);
        Assert.False(query.Predicate!.Compile()(0));
        Assert.Equal("4", query.Selector.Compile()(4));
    }

    [Fact]
    public void RejectsMissingSelectorAndNullOrdering()
    {
        Assert.Throws<ArgumentNullException>("selector", () => new Query<int, int>(null, null!));
        Assert.Throws<ArgumentNullException>("orderings",
            () => new Query<int>(orderings: [new QueryOrder<int, int>(x => x), null!]));
    }
}
