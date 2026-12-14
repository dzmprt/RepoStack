using System.Linq.Expressions;

namespace RepoStack.EntityFrameworkCore;

internal sealed class SqliteQuerySemantics : ExpressionVisitor
{
    internal static readonly SqliteQuerySemantics Instance = new();

    protected override Expression VisitBinary(BinaryExpression node)
    {
        var binary = (BinaryExpression)base.VisitBinary(node);
        if (binary.NodeType != ExpressionType.ExclusiveOr || binary.Method is not null)
            return binary;

        // SQLite has AND, OR and complement but no XOR operator.
        var left = binary.Left;
        var right = binary.Right;
        if (binary.Type == typeof(bool))
            return Expression.NotEqual(left, right);
        if (binary.Type == typeof(int) || binary.Type == typeof(long))
            return Expression.And(Expression.Or(left, right), Expression.Not(Expression.And(left, right)));
        return binary;
    }
}
