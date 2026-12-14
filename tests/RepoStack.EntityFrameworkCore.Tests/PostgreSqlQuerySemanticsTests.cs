using System.Linq.Expressions;

namespace RepoStack.EntityFrameworkCore.Tests;

public sealed class PostgreSqlQuerySemanticsTests
{
    private sealed record Row(int Id, string? Name, int? Rank);

    [Fact]
    public void NullableOrderingAddsPresenceChecksInTheSameDirection()
    {
        var rows = new[] { new Row(1, "a", null), new Row(2, null, 2), new Row(3, "a", 1) }.AsQueryable();
        var query = rows.OrderBy(r => r.Name).ThenByDescending(r => r.Rank).ThenBy(r => r.Id);
        var rewritten = query.Rewrite(PostgreSqlQuerySemantics.Instance);

        Assert.Equal([2, 3, 1], rewritten.Select(r => r.Id));
        var orders = new List<(string Method, Type Key)>();
        for (var node = rewritten.Expression as MethodCallExpression; node != null;
             node = node.Arguments[0] as MethodCallExpression)
            orders.Add((node.Method.Name, node.Method.GetGenericArguments()[1]));

        orders.Reverse();
        Assert.Equal([("OrderBy", typeof(bool)), ("ThenBy", typeof(string)),
            ("ThenByDescending", typeof(bool)), ("ThenByDescending", typeof(int?)),
            ("ThenBy", typeof(int))], orders);
    }

    [Fact]
    public void FloatingPointValuesAreTruncatedBeforeIntegralCasts()
    {
        Expression<Func<decimal, double, long>> sum = (a, b) => (int)a + (long)b;
        var rewritten = (Expression<Func<decimal, double, long>>)PostgreSqlQuerySemantics.Instance.Visit(sum);
        Assert.NotSame(sum, rewritten);
        Assert.Equal(-1, rewritten.Compile()(2.9m, -3.2));
    }
}
