using System.Linq.Expressions;

namespace RepoStack.EntityFrameworkCore;

internal static class QueryExpressionRewriter
{
    internal static IQueryable<T> Rewrite<T>(this IQueryable<T> query, ExpressionVisitor visitor)
    {
        var expression = visitor.Visit(query.Expression);
        return ReferenceEquals(expression, query.Expression)
            ? query
            : query.Provider.CreateQuery<T>(expression);
    }
}
