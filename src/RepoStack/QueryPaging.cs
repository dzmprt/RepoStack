using System.Linq.Expressions;

namespace RepoStack;

internal static class QueryPaging
{
    internal static IQueryable<TEntity> ApplyForFirst<TEntity>(
        this IQuery<TEntity> query, IQueryable<TEntity> source, IReadOnlyList<LambdaExpression> keys)
        where TEntity : class
    {
        ArgumentNullException.ThrowIfNull(query);
        return QueryExecutionExtensions.UsesDefaultApplication<IQuery<TEntity>, Query<TEntity>>(query)
            ? QueryState<TEntity>.ApplyOrdered(source, query.Predicate, Stable(query.Orderings, keys))
            : query.ApplyWithoutPagination(source);
    }

    internal static IQueryable<TResult> ApplyForFirst<TEntity, TResult>(
        this IQuery<TEntity, TResult> query, IQueryable<TEntity> source, IReadOnlyList<LambdaExpression> keys)
        where TEntity : class
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(query.Selector);
        return QueryExecutionExtensions.UsesDefaultApplication<IQuery<TEntity, TResult>, Query<TEntity, TResult>>(query)
            ? QueryState<TEntity>.ApplyOrdered(source, query.Predicate, Stable(query.Orderings, keys)).Select(query.Selector)
            : query.ApplyWithoutPagination(source);
    }

    // Preserve user ordering and add missing key columns to resolve ties.
    internal static IReadOnlyList<IQueryOrder<TEntity>> Stable<TEntity>(
        IReadOnlyList<IQueryOrder<TEntity>> orderings, IReadOnlyList<LambdaExpression> keys)
    {
        List<IQueryOrder<TEntity>>? result = null;
        for (var i = 0; i < keys.Count; i++)
        {
            var key = keys[i];
            if (key.Body is MemberExpression member && Contains(orderings, member))
                continue;
            if (result is null)
            {
                result = new List<IQueryOrder<TEntity>>(orderings.Count + keys.Count);
                result.AddRange(orderings);
            }
            result.Add(new KeyOrder<TEntity>(key));
        }
        return result ?? orderings;
    }

    private static bool Contains<TEntity>(IReadOnlyList<IQueryOrder<TEntity>> orderings, MemberExpression key)
    {
        for (var i = 0; i < orderings.Count; i++)
        {
            if (orderings[i].KeySelectorExpression?.Body is MemberExpression existing &&
                existing.Expression is ParameterExpression && existing.Member == key.Member)
                return true;
        }
        return false;
    }

    private sealed class KeyOrder<TEntity>(LambdaExpression key) : IQueryOrder<TEntity>
    {
        public LambdaExpression KeySelectorExpression => key;

        public IOrderedQueryable<TEntity> Apply(IQueryable<TEntity> source) =>
            Order(source, nameof(Queryable.OrderBy));

        public IOrderedQueryable<TEntity> ApplyThen(IOrderedQueryable<TEntity> source) =>
            Order(source, nameof(Queryable.ThenBy));

        private IOrderedQueryable<TEntity> Order(IQueryable<TEntity> source, string method) =>
            (IOrderedQueryable<TEntity>)source.Provider.CreateQuery<TEntity>(Expression.Call(
                typeof(Queryable), method, [typeof(TEntity), key.ReturnType], source.Expression, Expression.Quote(key)));
    }
}
