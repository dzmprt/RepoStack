using Xunit;

namespace RepoStack.Tests;

public sealed class QueryOrderTests
{
    [Fact]
    public void ExposesTypedAndUntypedSelector()
    {
        var order = new QueryOrder<string, int>(s => s.Length, descending: true);
        IQueryOrder<string> metadata = order;
        Assert.True(metadata.Descending);
        Assert.Same(order.KeySelector, metadata.KeySelectorExpression);
        Assert.Equal(3, order.KeySelector.Compile()("abc"));
        Assert.Throws<ArgumentNullException>("keySelector", () => new QueryOrder<int, int>(null!));
    }

    [Fact]
    public void CustomOrderCanOmitMetadata()
    {
        IQueryOrder<int> order = new AbsoluteOrder();
        Assert.Null(order.KeySelectorExpression);
        Assert.False(order.Descending);
        Assert.Equal([1, -2, 3], new[] { -2, 3, 1 }.AsQueryable().ApplyOrdering([order]));
    }

    private sealed class AbsoluteOrder : IQueryOrder<int>
    {
        public IOrderedQueryable<int> Apply(IQueryable<int> source) => source.OrderBy(x => Math.Abs(x));
        public IOrderedQueryable<int> ApplyThen(IOrderedQueryable<int> source) => source.ThenBy(x => Math.Abs(x));
    }
}
