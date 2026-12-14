using System.Linq.Expressions;
using System.Reflection;

namespace RepoStack.EntityFrameworkCore;

internal sealed class PostgreSqlQuerySemantics : ExpressionVisitor
{
    internal static readonly PostgreSqlQuerySemantics Instance = new();
    private static readonly MethodInfo TruncateDecimal =
        typeof(Math).GetMethod(nameof(Math.Truncate), [typeof(decimal)])!;

    private static readonly MethodInfo TruncateDouble =
        typeof(Math).GetMethod(nameof(Math.Truncate), [typeof(double)])!;

    protected override Expression VisitMethodCall(MethodCallExpression node)
    {
        var call = (MethodCallExpression)base.VisitMethodCall(node);
        if (call.Method.DeclaringType != typeof(Queryable) ||
            call.Method.Name is not (nameof(Queryable.OrderBy) or nameof(Queryable.OrderByDescending)
                or nameof(Queryable.ThenBy) or nameof(Queryable.ThenByDescending)) ||
            call.Arguments.Count != 2 ||
            call.Arguments[1] is not UnaryExpression { Operand: LambdaExpression key } ||
            (key.ReturnType.IsValueType && Nullable.GetUnderlyingType(key.ReturnType) is null))
            return call;

        // PostgreSQL sorts null above non-null values. Sort by presence before the actual key.
        var present = Expression.Lambda(Expression.NotEqual(key.Body, Expression.Constant(null, key.ReturnType)), key.Parameters);
        var entity = call.Method.GetGenericArguments()[0];
        var grouped = Expression.Call(typeof(Queryable), call.Method.Name, [entity, typeof(bool)],
            call.Arguments[0], Expression.Quote(present));
        var then = call.Method.Name is nameof(Queryable.OrderByDescending) or nameof(Queryable.ThenByDescending)
            ? nameof(Queryable.ThenByDescending) : nameof(Queryable.ThenBy);
        return Expression.Call(typeof(Queryable), then, [entity, key.ReturnType], grouped, call.Arguments[1]);
    }

    protected override Expression VisitUnary(UnaryExpression node)
    {
        var conversion = (UnaryExpression)base.VisitUnary(node);
        var target = Nullable.GetUnderlyingType(conversion.Type) ?? conversion.Type;
        if (conversion.NodeType is not (ExpressionType.Convert or ExpressionType.ConvertChecked) ||
            (conversion.Operand.Type != typeof(decimal) && conversion.Operand.Type != typeof(double)) ||
            (target != typeof(int) && target != typeof(long)))
        {
            return conversion;
        }

        return conversion.Update(Expression.Call(conversion.Operand.Type == typeof(decimal) ? TruncateDecimal : TruncateDouble, conversion.Operand));
    }
}
