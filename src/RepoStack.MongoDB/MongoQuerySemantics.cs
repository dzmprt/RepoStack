using System.Linq.Expressions;

namespace RepoStack.MongoDB;

internal sealed class MongoQuerySemantics : ExpressionVisitor
{
    private static readonly MongoQuerySemantics Instance = new();
    private static readonly ConstantExpression EmptyString = Expression.Constant(string.Empty);

    internal static IQueryable<T> Normalize<T>(IQueryable<T> query) => query.Rewrite(Instance);

    internal static Expression<TDelegate> Normalize<TDelegate>(Expression<TDelegate> lambda) =>
        (Expression<TDelegate>)Instance.Visit(lambda);

    protected override Expression VisitBinary(BinaryExpression node)
    {
        var binary = (BinaryExpression)base.VisitBinary(node);
        if (binary.NodeType == ExpressionType.ExclusiveOr && binary.Type == typeof(bool))
        {
            return Expression.NotEqual(binary.Left, binary.Right);
        }

        if (binary.NodeType == ExpressionType.Divide && binary.Method is null &&
            (binary.Type == typeof(int) || binary.Type == typeof(long)))
        {
            // MongoDB's integral division otherwise produces a double. Decimal128 retains long precision.
            return Expression.Convert(Expression.Divide(
                Expression.Convert(binary.Left, typeof(decimal)),
                Expression.Convert(binary.Right, typeof(decimal))), binary.Type);
        }

        if (binary.NodeType == ExpressionType.Add && binary.Method?.DeclaringType == typeof(string) &&
            binary.Left.Type == typeof(string) && binary.Right.Type == typeof(string))
        {
            return binary.Update(
                Expression.Coalesce(binary.Left, EmptyString),
                binary.Conversion,
                Expression.Coalesce(binary.Right, EmptyString));
        }

        return binary;
    }
}
