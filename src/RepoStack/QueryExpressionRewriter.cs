using System.Linq.Expressions;

namespace RepoStack;

internal static class QueryExpressionRewriter
{
    internal static IQueryable<T> Rewrite<T>(this IQueryable<T> query, ExpressionVisitor visitor)
    {
        var expression = visitor.Visit(query.Expression);
        return ReferenceEquals(expression, query.Expression)
            ? query
            : query.Provider.CreateQuery<T>(expression);
    }

    internal static Expression? GetIntegralAnyMembershipValue(MethodCallExpression call)
    {
        if (call.Method.DeclaringType != typeof(Enumerable) ||
            call.Method.Name != nameof(Enumerable.Any) ||
            call.Arguments.Count != 2 ||
            call.Arguments[1] is not LambdaExpression
            {
                Parameters: [var item],
                Body: BinaryExpression { NodeType: ExpressionType.Equal, Method: null } equality
            })
        {
            return null;
        }

        var itemType = Nullable.GetUnderlyingType(item.Type) ?? item.Type;
        if (!IsIntegral(itemType))
        {
            return null;
        }

        var value = equality.Left == item ? equality.Right : equality.Right == item ? equality.Left : null;
        if (value is null)
        {
            return null;
        }

        var detector = new ParameterDetector(item);
        detector.Visit(value);
        return detector.Found ? null : value;
    }

    internal static bool IsIntegral(Type type) =>
        type == typeof(byte) || type == typeof(sbyte) || type == typeof(short) || type == typeof(ushort) ||
        type == typeof(int) || type == typeof(uint) || type == typeof(long) || type == typeof(ulong);

    private sealed class ParameterDetector(ParameterExpression parameter) : ExpressionVisitor
    {
        public bool Found { get; private set; }

        protected override Expression VisitParameter(ParameterExpression node)
        {
            Found |= node == parameter;
            return node;
        }
    }
}
