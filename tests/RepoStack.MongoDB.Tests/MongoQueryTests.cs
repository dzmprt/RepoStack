using System.Linq.Expressions;
using MongoDB.Driver;

namespace RepoStack.MongoDB.Tests;

public sealed class MongoQueryTests
{
    private sealed class Row
    {
        public string? Name { get; init; }
        public int Rank;
    }

    [Fact]
    public void DistinctPageSkipsUniqueRowsAndStopsWhenFull()
    {
        var page = new DistinctPage<Row>(limit: 2, offset: 1, projection: true);
        var first = new Row { Name = "a", Rank = 2 };
        var second = new Row { Name = "b", Rank = 2 };

        Assert.False(page.Add(new Row { Name = "a", Rank = 1 }));
        Assert.False(page.Add(new Row { Name = "a", Rank = 1 }));
        Assert.False(page.Add(first));
        Assert.False(page.Add(new Row { Name = "a", Rank = 2 }));
        Assert.True(page.Add(second));
        Assert.Equal([first, second], page.ToArray());
    }

    [Fact]
    public void UnboundedDistinctPagePreservesEntityEquality()
    {
        var page = new DistinctPage<Row>(null, null, projection: false);
        var first = new Row();
        var second = new Row();

        Assert.False(page.Add(first));
        Assert.False(page.Add(first));
        Assert.False(page.Add(second));
        Assert.Equal([first, second], page.ToArray());
    }

    [Fact]
    public void IntegralDivisionUsesDecimalPrecisionAndTruncatesTowardsZero()
    {
        Expression<Func<long, long>> divide = value => value / 2;
        var normalized = MongoQuerySemantics.Normalize(divide);
        var conversion = Assert.IsAssignableFrom<UnaryExpression>(normalized.Body);
        Assert.Equal(typeof(decimal), conversion.Operand.Type);
        var evaluate = normalized.Compile();
        Assert.Equal(long.MaxValue / 2, evaluate(long.MaxValue));
        Assert.Equal(-2, evaluate(-5));
    }

    [Fact]
    public void FloatingPointCastsExplicitlyTruncateBeforeComparison()
    {
        Expression<Func<decimal, double, bool>> predicate = (a, b) => (long)a == (int)b;
        var normalized = MongoQuerySemantics.Normalize(predicate);
        var comparison = Assert.IsAssignableFrom<BinaryExpression>(normalized.Body);
        var cast = Assert.IsAssignableFrom<UnaryExpression>(comparison.Left);
        var call = Assert.IsAssignableFrom<MethodCallExpression>(cast.Operand);
        Assert.Equal(nameof(Math.Truncate), call.Method.Name);
        Assert.True(normalized.Compile()(-2.9m, -2.1));
    }

    [Fact]
    public void BooleanXorBecomesInequalityAndStringConcatenationCoalescesNulls()
    {
        var rows = new[] { new Row(), new Row { Name = "A" }, new Row { Rank = 1 } }.AsQueryable();
        var query = rows.Where(row => (row.Rank == 0) ^ (row.Name != null))
            .Select(row => row.Name + "!");

        var normalized = MongoQuerySemantics.Normalize(query);

        Assert.NotSame(query, normalized);
        Assert.Equal(["!"], normalized);
        Assert.Contains("!=", normalized.Expression.ToString());
        Assert.Contains("??", normalized.Expression.ToString());
        Assert.Same(rows, MongoQuerySemantics.Normalize(rows));
    }

    [Fact]
    public async Task PagingWithoutMappedIdFailsBeforeSendingAQuery()
    {
        var database = new MongoClient("mongodb://localhost:27017").GetDatabase("repostack-tests");
        using var transactions = new MongoDBTransactionManager(database.Client);
        var provider = new BaseMongoDBProvider<Row>(database, new MongoDBOptions(), transactions);
        var entities = new Query<Row>(limit: 1);
        var ranks = new Query<Row, int>(null, row => row.Rank, offset: 1);

        await Assert.ThrowsAsync<NotSupportedException>(() => provider.ToArrayAsync(entities, default).AsTask());
        await Assert.ThrowsAsync<NotSupportedException>(() => provider.ToArrayAsync(ranks, default).AsTask());
        await Assert.ThrowsAsync<NotSupportedException>(() => provider.DistinctAsync(entities, default).AsTask());
        await Assert.ThrowsAsync<NotSupportedException>(() => provider.DistinctAsync(ranks, default).AsTask());
    }
}
