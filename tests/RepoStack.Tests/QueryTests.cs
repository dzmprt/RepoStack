using System.Linq.Expressions;
using RepoStack;

namespace RepoStack.Tests;

public sealed class QueryTests
{
    private sealed record Item(int Id, string Name, int Score);

    private static IQueryable<Item> Items => new[]
    {
        new Item(1, "a", 3),
        new Item(2, "b", 1),
        new Item(3, "c", 2),
        new Item(4, "d", 4)
    }.AsQueryable();

    private sealed class DerivedQuery : Query<Item>;

    private sealed class ReimplementedQuery : Query<Item>, IQuery<Item>
    {
        IQueryable<Item> IQuery<Item>.ApplyQuery(IQueryable<Item> source) => source.Where(row => row.Id > 2);
    }

    [Fact]
    public void DerivedQueriesOnlyUseDefaultApplicationWhenTheyInheritTheImplementation()
    {
        Assert.True(QueryExecutionExtensions.UsesDefaultApplication<IQuery<Item>, Query<Item>>(new DerivedQuery()));
        IQuery<Item> custom = new ReimplementedQuery();
        Assert.False(QueryExecutionExtensions.UsesDefaultApplication<IQuery<Item>, Query<Item>>(custom));
        Assert.Equal([3, 4], custom.ApplyForFirst(Items, []).Select(row => row.Id));
    }

    [Fact]
    public void EntityDistinctRemovesDuplicatesBeforeSkipping()
    {
        var source = Items.Take(1).Concat(Items);
        Assert.Equal([2, 3], new Query<Item>(limit: 2, offset: 1).ApplyDistinct(source).Select(row => row.Id));
        Assert.Equal(Items, new Query<Item>().ApplyDistinct(source));
    }

    [Fact]
    public void BatchValidationRejectsNullEmptyAndMissingElements()
    {
        Assert.Throws<ArgumentNullException>(() => MutationTransaction.ValidateBatch<Item>(null!, "items", "Add"));
        Assert.Throws<ArgumentException>(() => MutationTransaction.ValidateBatch<Item>([], "items", "Add"));
        Assert.Throws<ArgumentException>(() => MutationTransaction.ValidateBatch<Item>([null!], "items", "Add"));
        Assert.Contains(nameof(Item), MutationTransaction.MissingEntity<Item>().Message);
    }

    [Fact]
    public void FirstUsesKeysToBreakTiesBeforeProjectionAndIgnoresPaging()
    {
        var rows = new[] { new Item(3, "c", 1), new Item(2, "b", 1), new Item(1, "a", 2) }.AsQueryable();
        Expression<Func<Item, int>> key = item => item.Id;
        var query = new Query<Item, string>(null, item => item.Name,
            [new QueryOrder<Item, int>(item => item.Score)], limit: 1, offset: 1);

        Assert.Equal(["b", "c", "a"], query.ApplyForFirst(rows, [key]));
    }

    [Fact]
    public void StableOrderingAppendsOnlyMissingPartsOfCompositeKey()
    {
        Expression<Func<Item, int>> score = item => item.Score;
        Expression<Func<Item, int>> id = item => item.Id;
        var query = new Query<Item>(orderings: [new QueryOrder<Item, int>(score, descending: true)]);

        var stable = QueryPaging.Stable(query.Orderings, [score, id]);

        Assert.Equal(2, stable.Count);
        Assert.Same(query.Orderings[0], stable[0]);
        Assert.Same(id, stable[1].KeySelectorExpression);
        Assert.Single(query.Orderings);
        Assert.Same(stable, QueryPaging.Stable(stable, [score, id]));
        Assert.Equal([1, 2, 3, 4], new Query<Item>().ApplyForFirst(Items.Reverse(), [id]).Select(item => item.Id));
    }

    [Fact]
    public void QueryAppliesPredicateOrderingPagingAndCopiesOrderings()
    {
        var orderings = new IQueryOrder<Item>[] { new QueryOrder<Item, int>(item => item.Score) };
        var query = new Query<Item>(item => item.Id > 1, orderings, limit: 2, offset: 1);
        orderings[0] = new QueryOrder<Item, int>(item => item.Id);

        var result = query.ApplyQuery(Items).ToArray();

        Assert.Equal([new Item(3, "c", 2), new Item(4, "d", 4)], result);
    }

    [Fact]
    public void QuerySupportsMultipleOrderingsAndNoPaging()
    {
        var query = new Query<Item>(item => item.Id > 0,
            [new QueryOrder<Item, int>(item => item.Score), new QueryOrder<Item, string>(item => item.Name, descending: true)]);

        Assert.Equal([2, 3, 1, 4], query.ApplyQuery(Items).Select(item => item.Id));
    }

    [Fact]
    public void QuerySupportsLimitAndOffsetIndependently()
    {
        var offsetOnly = new Query<Item>(orderings: [new QueryOrder<Item, int>(item => item.Id)], offset: 2);
        var limitOnly = new Query<Item>(orderings: [new QueryOrder<Item, int>(item => item.Id)], limit: 2);

        Assert.Equal([3, 4], offsetOnly.ApplyQuery(Items).Select(item => item.Id));
        Assert.Equal([1, 2], limitOnly.ApplyQuery(Items).Select(item => item.Id));
    }

    [Fact]
    public void ProjectedQueryAppliesAllOperationsAndSelector()
    {
        var query = new Query<Item, string>(item => item.Score > 0, item => item.Name,
            [new QueryOrder<Item, int>(item => item.Id, descending: true)], limit: 2, offset: 1);

        Assert.Equal(["c", "b"], query.ApplyQuery(Items));
    }

    [Fact]
    public void QueryConstructorsRejectInvalidArguments()
    {
        Expression<Func<Item, bool>> predicate = item => true;
        Assert.Equal(4, new Query<Item>(null!).ApplyQuery(Items).Count());
        Assert.Throws<ArgumentOutOfRangeException>(() => new Query<Item>(predicate, null, limit: 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new Query<Item>(predicate, null, offset: -1));
        Assert.Throws<ArgumentNullException>(() => new Query<Item>(predicate, new IQueryOrder<Item>[] { null! }));
        Assert.Equal(["a", "b", "c", "d"], new Query<Item, string>(null!, item => item.Name).ApplyQuery(Items));
        Assert.Throws<ArgumentNullException>(() => new Query<Item, string>(predicate, null!));
        Assert.Throws<ArgumentOutOfRangeException>(() => new Query<Item, string>(predicate, item => item.Name, limit: 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new Query<Item, string>(predicate, item => item.Name, offset: -1));
        Assert.Throws<ArgumentNullException>(() => new Query<Item, string>(predicate, item => item.Name, new IQueryOrder<Item>[] { null! }));
    }

    [Fact]
    public void ProjectedQuerySupportsDefaultsWithoutOrderingOrPaging()
    {
        var query = new Query<Item, string>(item => item.Id > 0, item => item.Name);
        var orderedQuery = new Query<Item, string>(item => item.Id > 0, item => item.Name,
            [new QueryOrder<Item, int>(item => item.Score), new QueryOrder<Item, int>(item => item.Id)]);

        Assert.Equal(["a", "b", "c", "d"], query.ApplyQuery(Items));
        Assert.Equal(["b", "c", "a", "d"], orderedQuery.ApplyQuery(Items));
    }

    [Fact]
    public void ApplyQueryRejectsNullSource()
    {
        var query = new Query<Item>(item => true);
        var projected = new Query<Item, string>(item => true, item => item.Name);

        Assert.Throws<ArgumentNullException>(() => query.ApplyQuery(null!));
        Assert.Throws<ArgumentNullException>(() => projected.ApplyQuery(null!));
    }

    [Fact]
    public void QueryOrderSupportsAscendingAndDescendingThenBy()
    {
        var ascending = new QueryOrder<Item, int>(item => item.Score);
        var descending = new QueryOrder<Item, int>(item => item.Score, descending: true);
        var ordered = ascending.Apply(Items);

        Assert.Equal([2, 3, 1, 4], ordered.Select(item => item.Id));
        Assert.Equal([4, 1, 3, 2], descending.Apply(Items).Select(item => item.Id));
        Assert.Equal([2, 3, 1, 4], ascending.ApplyThen(ordered).Select(item => item.Id));
        Assert.Throws<ArgumentNullException>(() => new QueryOrder<Item, int>(null!));
        Assert.Throws<ArgumentNullException>(() => ascending.Apply(null!));
        Assert.Throws<ArgumentNullException>(() => ascending.ApplyThen(null!));
    }

    [Fact]
    public void QueryKeepsAnIndependentReadOnlyOrderingSnapshot()
    {
        var orderings = new List<IQueryOrder<Item>>
        {
            new QueryOrder<Item, int>(item => item.Score)
        };
        var query = new Query<Item>(orderings: orderings);

        orderings.Clear();

        Assert.Single(query.Orderings);
        var readOnlyOrderings = Assert.IsAssignableFrom<IList<IQueryOrder<Item>>>(query.Orderings);
        Assert.Throws<NotSupportedException>(() => readOnlyOrderings.Add(null!));
    }

    [Fact]
    public void DistinctProjectionDeduplicatesBeforeApplyingPaging()
    {
        var source = new[] { new Item(1, "a", 1), new Item(2, "b", 1), new Item(3, "c", 2) }.AsQueryable();
        var query = new Query<Item, int>(null, item => item.Score,
            [new QueryOrder<Item, int>(item => item.Id)], limit: 1, offset: 1);

        Assert.Equal([2], query.ApplyDistinct(source));
    }

    [Fact]
    public void RemovingDeclaredPagingPreservesCustomFilteringAndRange()
    {
        var query = new CustomPagedQuery();

        Assert.Equal([3, 2], query.ApplyWithoutPagination(Items).Select(item => item.Id));
    }

    private sealed class CustomPagedQuery : IQuery<Item>
    {
        public Expression<Func<Item, bool>>? Predicate => null;
        public IReadOnlyList<IQueryOrder<Item>> Orderings => [];
        public int? Limit => 1;
        public int? Offset => null;

        public IQueryable<Item> ApplyQuery(IQueryable<Item> source) =>
            source.OrderByDescending(item => item.Id).Take(1..4).Where(item => item.Id > 1).Take(1);
    }

    private sealed class OpaqueOrder : IQueryOrder<Item>
    {
        public IOrderedQueryable<Item> Apply(IQueryable<Item> source) => source.OrderBy(row => row.Score);
        public IOrderedQueryable<Item> ApplyThen(IOrderedQueryable<Item> source) => source.ThenBy(row => row.Score);
    }

    [Fact]
    public void OpaqueOrderIsPreservedAndReceivesAKeyForTies()
    {
        IQueryOrder<Item> order = new OpaqueOrder();
        Assert.Null(order.KeySelectorExpression);
        Assert.False(order.Descending);
        Expression<Func<Item, int>> id = row => row.Id;
        var query = new Query<Item>(orderings: [order]);
        var rows = new[] { new Item(2, "a", 1), new Item(1, "b", 1), new Item(3, "c", 0) };
        Assert.Equal([3, 1, 2], query.ApplyForFirst(rows.AsQueryable(), [id]).Select(row => row.Id));
    }
}
