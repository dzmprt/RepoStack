using System.Linq.Expressions;

namespace RepoStack.PostgreSQL;

internal static class QueryExpressionRewriter
{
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

    internal static Expression StripTransparentConversions(Expression expression)
    {
        while (expression is UnaryExpression
               { NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked or ExpressionType.TypeAs } conversion)
        {
            if (conversion.Operand is ConstantExpression { Value: null } &&
                Nullable.GetUnderlyingType(conversion.Type) is not null && conversion.Method is null)
            {
                return Expression.Constant(null, conversion.Type);
            }

            var source = Nullable.GetUnderlyingType(conversion.Operand.Type) ?? conversion.Operand.Type;
            var target = Nullable.GetUnderlyingType(conversion.Type) ?? conversion.Type;
            if (conversion.Method is not null ||
                (source != target && !conversion.Type.IsAssignableFrom(conversion.Operand.Type) &&
                 !(source.IsEnum && Enum.GetUnderlyingType(source) == target)))
            {
                break;
            }

            expression = conversion.Operand;
        }

        return expression;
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
