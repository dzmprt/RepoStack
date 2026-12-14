using System.Linq.Expressions;
using System.Runtime.CompilerServices;

namespace RepoStack;

/// <summary>
/// Provides query application helpers shared by provider implementations.
/// </summary>
public static class QueryExecutionExtensions
{
    internal static bool UsesDefaultApplication<TQuery, TDefault>(TQuery query)
        where TQuery : class
        where TDefault : TQuery
    {
        var type = query.GetType();
        return type == typeof(TDefault) ||
            (query is TDefault && ApplicationMap<TQuery, TDefault>.Cache.GetValue(
                type, static t => new ApplicationMap<TQuery, TDefault>(t)).IsDefault);
    }

    // A derived query can explicitly reimplement any of the interface members.
    private sealed class ApplicationMap<TQuery, TDefault>(Type type)
    {
        internal static readonly ConditionalWeakTable<Type, ApplicationMap<TQuery, TDefault>> Cache = new();
        internal readonly bool IsDefault = type.GetInterfaceMap(typeof(TQuery)).TargetMethods
            .All(method => method.DeclaringType == typeof(TDefault));
    }

    /// <summary>
    /// Applies a query while removing its declared offset and limit.
    /// </summary>
    public static IQueryable<TEntity> ApplyWithoutPagination<TEntity>(
        this IQuery<TEntity> query,
        IQueryable<TEntity> source)
        where TEntity : class
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(source);
        return RemovePagination(
            query.ApplyQuery(source),
            query.Limit,
            query.Offset);
    }

    /// <summary>
    /// Applies a projected query while removing its declared offset and limit.
    /// </summary>
    public static IQueryable<TResult> ApplyWithoutPagination<TEntity, TResult>(
        this IQuery<TEntity, TResult> query,
        IQueryable<TEntity> source)
        where TEntity : class
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(source);
        return RemovePagination(
            query.ApplyQuery(source),
            query.Limit,
            query.Offset);
    }

    /// <summary>
    /// Applies a query, removes duplicate entities, and then applies its pagination.
    /// </summary>
    public static IQueryable<TEntity> ApplyDistinct<TEntity>(
        this IQuery<TEntity> query,
        IQueryable<TEntity> source)
        where TEntity : class
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(source);
        return ApplyPagination(
            query.ApplyWithoutPagination(source).Distinct(),
            query.Limit,
            query.Offset);
    }

    /// <summary>
    /// Applies a projected query, removes duplicate results, and then applies its pagination.
    /// </summary>
    public static IQueryable<TResult> ApplyDistinct<TEntity, TResult>(
        this IQuery<TEntity, TResult> query,
        IQueryable<TEntity> source)
        where TEntity : class
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(source);
        return ApplyPagination(
            query.ApplyWithoutPagination(source).Distinct(),
            query.Limit,
            query.Offset);
    }

    private static IQueryable<TResult> ApplyPagination<TResult>(
        IQueryable<TResult> query,
        int? limit,
        int? offset)
    {
        if (offset.HasValue)
        {
            query = query.Skip(offset.Value);
        }

        return limit.HasValue ? query.Take(limit.Value) : query;
    }

    private static IQueryable<TResult> RemovePagination<TResult>(
        IQueryable<TResult> query,
        int? limit,
        int? offset)
    {
        if (!limit.HasValue && !offset.HasValue)
        {
            return query;
        }

        var expression = new PaginationRemovingVisitor(limit, offset)
            .Visit(query.Expression);
        return ReferenceEquals(expression, query.Expression)
            ? query
            : query.Provider.CreateQuery<TResult>(expression);
    }

    private sealed class PaginationRemovingVisitor(
        int? limit,
        int? offset) : ExpressionVisitor
    {
        private int? remainingLimit = limit;
        private int? remainingOffset = offset;

        protected override Expression VisitMethodCall(MethodCallExpression node)
        {
            if (node.Method.DeclaringType != typeof(Queryable) ||
                node.Arguments.Count == 0)
            {
                return node;
            }

            if (node.Method.Name == nameof(Queryable.Take) &&
                remainingLimit.HasValue &&
                TryGetInteger(node.Arguments[1], out var take) &&
                take == remainingLimit.Value)
            {
                remainingLimit = null;
                return Visit(node.Arguments[0]);
            }

            if (node.Method.Name == nameof(Queryable.Skip) &&
                remainingOffset.HasValue &&
                TryGetInteger(node.Arguments[1], out var skip) &&
                skip == remainingOffset.Value)
            {
                remainingOffset = null;
                return Visit(node.Arguments[0]);
            }

            var source = Visit(node.Arguments[0]);
            if (ReferenceEquals(source, node.Arguments[0]))
            {
                return node;
            }

            var arguments = node.Arguments.ToArray();
            arguments[0] = source;
            return node.Update(node.Object, arguments);
        }

        private static bool TryGetInteger(Expression expression, out int value)
        {
            while (expression is UnaryExpression
                   {
                       NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked
                   } unary)
            {
                expression = unary.Operand;
            }

            if (expression is ConstantExpression { Value: int constant })
            {
                value = constant;
                return true;
            }

            value = default;
            return false;
        }
    }
}
