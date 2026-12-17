namespace RepoStack;

/// <summary>
/// Applies query descriptions to LINQ sources.
/// </summary>
public static class QueryExtensions
{
    /// <summary>
    /// Applies filtering, ordering and paging.
    /// </summary>
    /// <typeparam name="TEntity">
    /// The source element type.
    /// </typeparam>
    /// <param name="source">
    /// The source to query.
    /// </param>
    /// <param name="query">
    /// The query description to apply.
    /// </param>
    /// <returns>
    /// A deferred query over the source.
    /// </returns>
    public static IQueryable<TEntity> ApplyQuery<TEntity>(this IQueryable<TEntity> source, IQueryOptions<TEntity> query)
    {
        return source.ApplyFilter(query).ApplyOrdering(query.Orderings).ApplyPaging(query.Offset, query.Limit);
    }

    /// <summary>
    /// Applies filtering, ordering, paging and projection.
    /// </summary>
    /// <typeparam name="TEntity">
    /// The source element type.
    /// </typeparam>
    /// <typeparam name="TResult">
    /// The projected result type.
    /// </typeparam>
    /// <param name="source">
    /// The source to query.
    /// </param>
    /// <param name="query">
    /// The query description to apply.
    /// </param>
    /// <returns>
    /// A deferred query over the source.
    /// </returns>
    public static IQueryable<TResult> ApplyQuery<TEntity, TResult>(this IQueryable<TEntity> source, IQuery<TEntity, TResult> query)
    {
        return source.ApplyQuery((IQueryOptions<TEntity>)query).Select(query.Selector);
    }

    /// <summary>
    /// Applies only the predicate.
    /// </summary>
    /// <typeparam name="TEntity">
    /// The source element type.
    /// </typeparam>
    /// <param name="source">
    /// The source to query.
    /// </param>
    /// <param name="query">
    /// The query description to apply.
    /// </param>
    /// <returns>
    /// A deferred query over the source.
    /// </returns>
    public static IQueryable<TEntity> ApplyFilter<TEntity>(this IQueryable<TEntity> source, IQueryOptions<TEntity> query)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(query);
        return query.Predicate is null ? source : source.Where(query.Predicate);
    }

    /// <summary>
    /// Applies the primary and secondary sort criteria.
    /// </summary>
    /// <typeparam name="TEntity">
    /// The source element type.
    /// </typeparam>
    /// <param name="source">
    /// The source to query.
    /// </param>
    /// <param name="orderings">
    /// The sort criteria in priority order.
    /// </param>
    /// <returns>
    /// A deferred query over the source.
    /// </returns>
    public static IQueryable<TEntity> ApplyOrdering<TEntity>(this IQueryable<TEntity> source,
        IReadOnlyList<IQueryOrder<TEntity>> orderings)
    {
        if (orderings.Count == 0)
        {
            return source;
        }

        var ordered = orderings[0].Apply(source);
        for (var i = 1; i < orderings.Count; i++)
        {
            ordered = orderings[i].ApplyThen(ordered);
        }

        return ordered;
    }

    /// <summary>
    /// Skips the offset and then takes at most the limit.
    /// </summary>
    /// <typeparam name="TEntity">
    /// The source element type.
    /// </typeparam>
    /// <param name="source">
    /// The source to query.
    /// </param>
    /// <param name="offset">
    /// The number of items to skip, or null to start at the beginning.
    /// </param>
    /// <param name="limit">
    /// The maximum number of items to return, or null for all remaining items.
    /// </param>
    /// <returns>
    /// A deferred query over the source.
    /// </returns>
    public static IQueryable<TEntity> ApplyPaging<TEntity>(this IQueryable<TEntity> source, int? offset, int? limit)
    {
        if (offset.HasValue)
        {
            source = source.Skip(offset.Value);
        }

        if (limit.HasValue)
        {
            source = source.Take(limit.Value);
        }

        return source;
    }
}
