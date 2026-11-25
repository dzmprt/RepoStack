using System.Linq.Expressions;
using System.Reflection;

namespace RepoStack.EntityFrameworkCore;

internal sealed class PostgreSqlQuerySemantics : ExpressionVisitor
{
    internal static readonly PostgreSqlQuerySemantics Instance = new();
    private static readonly MethodInfo TruncateDecimal =
        typeof(Math).GetMethod(nameof(Math.Truncate), [typeof(decimal)])!;

    protected override Expression VisitUnary(UnaryExpression node)
    {
        var conversion = (UnaryExpression)base.VisitUnary(node);
        if (conversion.NodeType is not (ExpressionType.Convert or ExpressionType.ConvertChecked) ||
            conversion.Operand.Type != typeof(decimal) ||
            (Nullable.GetUnderlyingType(conversion.Type) ?? conversion.Type) != typeof(int))
        {
            return conversion;
        }

        return conversion.Update(Expression.Call(TruncateDecimal, conversion.Operand));
    }
}
