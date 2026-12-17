using System.Linq.Expressions;
using System.Runtime.CompilerServices;

namespace RepoStack;

/// <summary>
/// Convenience overloads for entity and projection queries.
/// </summary>
public static class ProviderExtensions
{
    extension<TEntity>(IProvider<TEntity> provider) where TEntity : class
    {
        /// <summary>
        /// Determines whether any entity matches.
        /// </summary>
        /// <param name="cancellationToken">
        /// The cancellation token.
        /// </param>
        /// <returns>
        /// <see langword="true"/> if at least one row matches.
        /// </returns>
        public ValueTask<bool> AnyAsync(
            CancellationToken cancellationToken)
        {
            return provider.AnyAsync(
                new Query<TEntity>(),
                cancellationToken);
        }

        /// <summary>
        /// Determines whether any entity matches.
        /// </summary>
        /// <param name="predicate">
        /// The filter expression.
        /// </param>
        /// <param name="cancellationToken">
        /// The cancellation token.
        /// </param>
        /// <returns>
        /// <see langword="true"/> if at least one row matches.
        /// </returns>
        public ValueTask<bool> AnyAsync(
            Expression<Func<TEntity, bool>>? predicate,
            CancellationToken cancellationToken)
        {
            return provider.AnyAsync(
                new Query<TEntity>(
                    predicate),
                cancellationToken);
        }

        /// <summary>
        /// Counts matching entities.
        /// </summary>
        /// <param name="cancellationToken">
        /// The cancellation token.
        /// </param>
        /// <returns>
        /// The number of matching rows.
        /// </returns>
        public ValueTask<long> CountAsync(
            CancellationToken cancellationToken)
        {
            return provider.CountAsync(
                new Query<TEntity>(),
                cancellationToken);
        }

        /// <summary>
        /// Counts matching entities.
        /// </summary>
        /// <param name="predicate">
        /// The filter expression.
        /// </param>
        /// <param name="cancellationToken">
        /// The cancellation token.
        /// </param>
        /// <returns>
        /// The number of matching rows.
        /// </returns>
        public ValueTask<long> CountAsync(
            Expression<Func<TEntity, bool>>? predicate,
            CancellationToken cancellationToken)
        {
            return provider.CountAsync(
                new Query<TEntity>(
                    predicate),
                cancellationToken);
        }

        /// <summary>
        /// Returns distinct results.
        /// </summary>
        /// <param name="cancellationToken">
        /// The cancellation token.
        /// </param>
        /// <returns>
        /// The unique results after applying any requested paging.
        /// </returns>
        public ValueTask<TEntity[]> DistinctAsync(
            CancellationToken cancellationToken)
        {
            return provider.DistinctAsync(
                new Query<TEntity>(),
                cancellationToken);
        }

        /// <summary>
        /// Returns distinct results.
        /// </summary>
        /// <param name="predicate">
        /// The filter expression.
        /// </param>
        /// <param name="cancellationToken">
        /// The cancellation token.
        /// </param>
        /// <returns>
        /// The unique results after applying any requested paging.
        /// </returns>
        public ValueTask<TEntity[]> DistinctAsync(
            Expression<Func<TEntity, bool>> predicate,
            CancellationToken cancellationToken)
        {
            return provider.DistinctAsync(
                new Query<TEntity>(
                    predicate),
                cancellationToken);
        }

        /// <summary>
        /// Returns distinct results after projection.
        /// </summary>
        /// <typeparam name="TResult">
        /// The projected result type.
        /// </typeparam>
        /// <param name="predicate">
        /// The filter expression.
        /// </param>
        /// <param name="selector">
        /// The value to select.
        /// </param>
        /// <param name="cancellationToken">
        /// The cancellation token.
        /// </param>
        /// <returns>
        /// The unique results after applying any requested paging.
        /// </returns>
        public ValueTask<TResult[]> DistinctAsync<TResult>(
            Expression<Func<TEntity, bool>>? predicate,
            Expression<Func<TEntity, TResult>> selector,
            CancellationToken cancellationToken)
        {
            return provider.DistinctAsync(
                new Query<TEntity, TResult>(
                    predicate,
                    selector),
                cancellationToken);
        }

        /// <summary>
        /// Returns distinct results after projection, applying paging after deduplication.
        /// </summary>
        /// <typeparam name="TResult">
        /// The projected result type.
        /// </typeparam>
        /// <param name="predicate">
        /// The filter expression.
        /// </param>
        /// <param name="selector">
        /// The value to select.
        /// </param>
        /// <param name="ordering">
        /// The sort criterion.
        /// </param>
        /// <param name="limit">
        /// The maximum number of results.
        /// </param>
        /// <param name="offset">
        /// The number of results to skip.
        /// </param>
        /// <param name="cancellationToken">
        /// The cancellation token.
        /// </param>
        /// <returns>
        /// The unique results after applying any requested paging.
        /// </returns>
        [OverloadResolutionPriority(-1)]
        public ValueTask<TResult[]> DistinctAsync<TResult>(
            Expression<Func<TEntity, bool>>? predicate,
            Expression<Func<TEntity, TResult>> selector,
            IQueryOrder<TEntity> ordering,
            int? limit,
            int? offset,
            CancellationToken cancellationToken)
        {
            return provider.DistinctAsync(
                predicate,
                selector,
                [ordering],
                limit,
                offset,
                cancellationToken);
        }

        /// <summary>
        /// Returns distinct results after projection, applying paging after deduplication.
        /// </summary>
        /// <typeparam name="TResult">
        /// The projected result type.
        /// </typeparam>
        /// <param name="predicate">
        /// The filter expression.
        /// </param>
        /// <param name="selector">
        /// The value to select.
        /// </param>
        /// <param name="orderings">
        /// The sort criteria.
        /// </param>
        /// <param name="limit">
        /// The maximum number of results.
        /// </param>
        /// <param name="offset">
        /// The number of results to skip.
        /// </param>
        /// <param name="cancellationToken">
        /// The cancellation token.
        /// </param>
        /// <returns>
        /// The unique results after applying any requested paging.
        /// </returns>
        public ValueTask<TResult[]> DistinctAsync<TResult>(
            Expression<Func<TEntity, bool>>? predicate,
            Expression<Func<TEntity, TResult>> selector,
            IQueryOrder<TEntity>[]? orderings,
            int? limit,
            int? offset,
            CancellationToken cancellationToken)
        {
            return provider.DistinctAsync(
                new Query<TEntity, TResult>(
                    predicate,
                    selector,
                    orderings,
                    limit,
                    offset),
                cancellationToken);
        }

        /// <summary>
        /// Returns the first match. Throws if no entity matches.
        /// </summary>
        /// <param name="cancellationToken">
        /// The cancellation token.
        /// </param>
        /// <returns>
        /// The first matching result.
        /// </returns>
        /// <exception cref="InvalidOperationException">
        /// No row matches the filter.
        /// </exception>
        public ValueTask<TEntity> FirstAsync(
            CancellationToken cancellationToken)
        {
            return provider.FirstAsync(
                new Query<TEntity>(),
                cancellationToken);
        }

        /// <summary>
        /// Returns the first match. Throws if no entity matches.
        /// </summary>
        /// <param name="predicate">
        /// The filter expression.
        /// </param>
        /// <param name="cancellationToken">
        /// The cancellation token.
        /// </param>
        /// <returns>
        /// The first matching result.
        /// </returns>
        /// <exception cref="InvalidOperationException">
        /// No row matches the filter.
        /// </exception>
        public ValueTask<TEntity> FirstAsync(
            Expression<Func<TEntity, bool>>? predicate,
            CancellationToken cancellationToken)
        {
            return provider.FirstAsync(
                new Query<TEntity>(
                    predicate),
                cancellationToken);
        }

        /// <summary>
        /// Returns the first match in the requested order. Throws if no entity matches.
        /// </summary>
        /// <param name="predicate">
        /// The filter expression.
        /// </param>
        /// <param name="ordering">
        /// The sort criterion.
        /// </param>
        /// <param name="cancellationToken">
        /// The cancellation token.
        /// </param>
        /// <returns>
        /// The first matching result.
        /// </returns>
        /// <exception cref="InvalidOperationException">
        /// No row matches the filter.
        /// </exception>
        [OverloadResolutionPriority(-1)]
        public ValueTask<TEntity> FirstAsync(
            Expression<Func<TEntity, bool>>? predicate,
            IQueryOrder<TEntity> ordering,
            CancellationToken cancellationToken)
        {
            return provider.FirstAsync(
                predicate,
                [ordering],
                cancellationToken);
        }

        /// <summary>
        /// Returns the first match in the requested order. Throws if no entity matches.
        /// </summary>
        /// <param name="predicate">
        /// The filter expression.
        /// </param>
        /// <param name="orderings">
        /// The sort criteria.
        /// </param>
        /// <param name="cancellationToken">
        /// The cancellation token.
        /// </param>
        /// <returns>
        /// The first matching result.
        /// </returns>
        /// <exception cref="InvalidOperationException">
        /// No row matches the filter.
        /// </exception>
        public ValueTask<TEntity> FirstAsync(
            Expression<Func<TEntity, bool>>? predicate,
            IQueryOrder<TEntity>[]? orderings,
            CancellationToken cancellationToken)
        {
            return provider.FirstAsync(
                new Query<TEntity>(
                    predicate,
                    orderings),
                cancellationToken);
        }

        /// <summary>
        /// Returns the first match using the selector. Throws if no entity matches.
        /// </summary>
        /// <typeparam name="TResult">
        /// The projected result type.
        /// </typeparam>
        /// <param name="predicate">
        /// The filter expression.
        /// </param>
        /// <param name="selector">
        /// The value to select.
        /// </param>
        /// <param name="cancellationToken">
        /// The cancellation token.
        /// </param>
        /// <returns>
        /// The first matching result.
        /// </returns>
        /// <exception cref="InvalidOperationException">
        /// No row matches the filter.
        /// </exception>
        public ValueTask<TResult> FirstAsync<TResult>(
            Expression<Func<TEntity, bool>>? predicate,
            Expression<Func<TEntity, TResult>> selector,
            CancellationToken cancellationToken)
        {
            return provider.FirstAsync(
                new Query<TEntity, TResult>(
                    predicate,
                    selector),
                cancellationToken);
        }

        /// <summary>
        /// Returns the first match using the selector in the requested order. Throws if no entity matches.
        /// </summary>
        /// <typeparam name="TResult">
        /// The projected result type.
        /// </typeparam>
        /// <param name="predicate">
        /// The filter expression.
        /// </param>
        /// <param name="selector">
        /// The value to select.
        /// </param>
        /// <param name="ordering">
        /// The sort criterion.
        /// </param>
        /// <param name="cancellationToken">
        /// The cancellation token.
        /// </param>
        /// <returns>
        /// The first matching result.
        /// </returns>
        /// <exception cref="InvalidOperationException">
        /// No row matches the filter.
        /// </exception>
        [OverloadResolutionPriority(-1)]
        public ValueTask<TResult> FirstAsync<TResult>(
            Expression<Func<TEntity, bool>>? predicate,
            Expression<Func<TEntity, TResult>> selector,
            IQueryOrder<TEntity> ordering,
            CancellationToken cancellationToken)
        {
            return provider.FirstAsync(
                predicate,
                selector,
                [ordering],
                cancellationToken);
        }

        /// <summary>
        /// Returns the first match using the selector in the requested order. Throws if no entity matches.
        /// </summary>
        /// <typeparam name="TResult">
        /// The projected result type.
        /// </typeparam>
        /// <param name="predicate">
        /// The filter expression.
        /// </param>
        /// <param name="selector">
        /// The value to select.
        /// </param>
        /// <param name="orderings">
        /// The sort criteria.
        /// </param>
        /// <param name="cancellationToken">
        /// The cancellation token.
        /// </param>
        /// <returns>
        /// The first matching result.
        /// </returns>
        /// <exception cref="InvalidOperationException">
        /// No row matches the filter.
        /// </exception>
        public ValueTask<TResult> FirstAsync<TResult>(
            Expression<Func<TEntity, bool>>? predicate,
            Expression<Func<TEntity, TResult>> selector,
            IQueryOrder<TEntity>[]? orderings,
            CancellationToken cancellationToken)
        {
            return provider.FirstAsync(
                new Query<TEntity, TResult>(
                    predicate,
                    selector,
                    orderings),
                cancellationToken);
        }

        /// <summary>
        /// Returns the first match or the default value.
        /// </summary>
        /// <param name="cancellationToken">
        /// The cancellation token.
        /// </param>
        /// <returns>
        /// The first match or the default value if there is no match.
        /// </returns>
        public ValueTask<TEntity?> FirstOrDefaultAsync(
            CancellationToken cancellationToken)
        {
            return provider.FirstOrDefaultAsync(
                new Query<TEntity>(),
                cancellationToken);
        }

        /// <summary>
        /// Returns the first match or the default value.
        /// </summary>
        /// <param name="predicate">
        /// The filter expression.
        /// </param>
        /// <param name="cancellationToken">
        /// The cancellation token.
        /// </param>
        /// <returns>
        /// The first match or the default value if there is no match.
        /// </returns>
        public ValueTask<TEntity?> FirstOrDefaultAsync(
            Expression<Func<TEntity, bool>>? predicate,
            CancellationToken cancellationToken)
        {
            return provider.FirstOrDefaultAsync(
                new Query<TEntity>(
                    predicate),
                cancellationToken);
        }

        /// <summary>
        /// Returns the first match or the default value in the requested order.
        /// </summary>
        /// <param name="predicate">
        /// The filter expression.
        /// </param>
        /// <param name="ordering">
        /// The sort criterion.
        /// </param>
        /// <param name="cancellationToken">
        /// The cancellation token.
        /// </param>
        /// <returns>
        /// The first match or the default value if there is no match.
        /// </returns>
        [OverloadResolutionPriority(-1)]
        public ValueTask<TEntity?> FirstOrDefaultAsync(
            Expression<Func<TEntity, bool>>? predicate,
            IQueryOrder<TEntity> ordering,
            CancellationToken cancellationToken)
        {
            return provider.FirstOrDefaultAsync(
                predicate,
                [ordering],
                cancellationToken);
        }

        /// <summary>
        /// Returns the first match or the default value in the requested order.
        /// </summary>
        /// <param name="predicate">
        /// The filter expression.
        /// </param>
        /// <param name="orderings">
        /// The sort criteria.
        /// </param>
        /// <param name="cancellationToken">
        /// The cancellation token.
        /// </param>
        /// <returns>
        /// The first match or the default value if there is no match.
        /// </returns>
        public ValueTask<TEntity?> FirstOrDefaultAsync(
            Expression<Func<TEntity, bool>>? predicate,
            IQueryOrder<TEntity>[]? orderings,
            CancellationToken cancellationToken)
        {
            return provider.FirstOrDefaultAsync(
                new Query<TEntity>(
                    predicate,
                    orderings),
                cancellationToken);
        }

        /// <summary>
        /// Returns the first match or the default value using the selector.
        /// </summary>
        /// <typeparam name="TResult">
        /// The projected result type.
        /// </typeparam>
        /// <param name="predicate">
        /// The filter expression.
        /// </param>
        /// <param name="selector">
        /// The value to select.
        /// </param>
        /// <param name="cancellationToken">
        /// The cancellation token.
        /// </param>
        /// <returns>
        /// The first match or the default value if there is no match.
        /// </returns>
        public ValueTask<TResult?> FirstOrDefaultAsync<TResult>(
            Expression<Func<TEntity, bool>>? predicate,
            Expression<Func<TEntity, TResult>> selector,
            CancellationToken cancellationToken)
        {
            return provider.FirstOrDefaultAsync(
                new Query<TEntity, TResult>(
                    predicate,
                    selector),
                cancellationToken);
        }

        /// <summary>
        /// Returns the first match or the default value using the selector in the requested order.
        /// </summary>
        /// <typeparam name="TResult">
        /// The projected result type.
        /// </typeparam>
        /// <param name="predicate">
        /// The filter expression.
        /// </param>
        /// <param name="selector">
        /// The value to select.
        /// </param>
        /// <param name="ordering">
        /// The sort criterion.
        /// </param>
        /// <param name="cancellationToken">
        /// The cancellation token.
        /// </param>
        /// <returns>
        /// The first match or the default value if there is no match.
        /// </returns>
        [OverloadResolutionPriority(-1)]
        public ValueTask<TResult?> FirstOrDefaultAsync<TResult>(
            Expression<Func<TEntity, bool>>? predicate,
            Expression<Func<TEntity, TResult>> selector,
            IQueryOrder<TEntity> ordering,
            CancellationToken cancellationToken)
        {
            return provider.FirstOrDefaultAsync(
                predicate,
                selector,
                [ordering],
                cancellationToken);
        }

        /// <summary>
        /// Returns the first match or the default value using the selector in the requested order.
        /// </summary>
        /// <typeparam name="TResult">
        /// The projected result type.
        /// </typeparam>
        /// <param name="predicate">
        /// The filter expression.
        /// </param>
        /// <param name="selector">
        /// The value to select.
        /// </param>
        /// <param name="orderings">
        /// The sort criteria.
        /// </param>
        /// <param name="cancellationToken">
        /// The cancellation token.
        /// </param>
        /// <returns>
        /// The first match or the default value if there is no match.
        /// </returns>
        public ValueTask<TResult?> FirstOrDefaultAsync<TResult>(
            Expression<Func<TEntity, bool>>? predicate,
            Expression<Func<TEntity, TResult>> selector,
            IQueryOrder<TEntity>[]? orderings,
            CancellationToken cancellationToken)
        {
            return provider.FirstOrDefaultAsync(
                new Query<TEntity, TResult>(
                    predicate,
                    selector,
                    orderings),
                cancellationToken);
        }

        /// <summary>
        /// Returns the maximum value or null for an empty result.
        /// </summary>
        /// <param name="selector">
        /// The value to select.
        /// </param>
        /// <param name="cancellationToken">
        /// The cancellation token.
        /// </param>
        /// <returns>
        /// The maximum value or <see langword="null"/> for an empty selection.
        /// </returns>
        public ValueTask<long?> MaxAsync(
            Expression<Func<TEntity, long>> selector,
            CancellationToken cancellationToken)
        {
            return provider.MaxAsync(
                selector,
                new Query<TEntity>(),
                cancellationToken);
        }

        /// <summary>
        /// Returns the maximum value or null for an empty result.
        /// </summary>
        /// <param name="selector">
        /// The value to select.
        /// </param>
        /// <param name="cancellationToken">
        /// The cancellation token.
        /// </param>
        /// <returns>
        /// The maximum value or <see langword="null"/> for an empty selection.
        /// </returns>
        public ValueTask<string?> MaxAsync(
            Expression<Func<TEntity, string>> selector,
            CancellationToken cancellationToken)
        {
            return provider.MaxAsync(
                selector,
                new Query<TEntity>(),
                cancellationToken);
        }

        /// <summary>
        /// Returns the maximum value or null for an empty result.
        /// </summary>
        /// <param name="predicate">
        /// The filter expression.
        /// </param>
        /// <param name="selector">
        /// The value to select.
        /// </param>
        /// <param name="cancellationToken">
        /// The cancellation token.
        /// </param>
        /// <returns>
        /// The maximum value or <see langword="null"/> for an empty selection.
        /// </returns>
        public ValueTask<long?> MaxAsync(
            Expression<Func<TEntity, bool>> predicate,
            Expression<Func<TEntity, long>> selector,
            CancellationToken cancellationToken)
        {
            return provider.MaxAsync(
                selector,
                new Query<TEntity>(
                    predicate),
                cancellationToken);
        }

        /// <summary>
        /// Returns the maximum value or null for an empty result.
        /// </summary>
        /// <param name="predicate">
        /// The filter expression.
        /// </param>
        /// <param name="selector">
        /// The value to select.
        /// </param>
        /// <param name="cancellationToken">
        /// The cancellation token.
        /// </param>
        /// <returns>
        /// The maximum value or <see langword="null"/> for an empty selection.
        /// </returns>
        public ValueTask<string?> MaxAsync(
            Expression<Func<TEntity, bool>> predicate,
            Expression<Func<TEntity, string>> selector,
            CancellationToken cancellationToken)
        {
            return provider.MaxAsync(
                selector,
                new Query<TEntity>(
                    predicate),
                cancellationToken);
        }

        /// <summary>
        /// Returns the minimum value or null for an empty result.
        /// </summary>
        /// <param name="selector">
        /// The value to select.
        /// </param>
        /// <param name="cancellationToken">
        /// The cancellation token.
        /// </param>
        /// <returns>
        /// The minimum value or <see langword="null"/> for an empty selection.
        /// </returns>
        public ValueTask<long?> MinAsync(
            Expression<Func<TEntity, long>> selector,
            CancellationToken cancellationToken)
        {
            return provider.MinAsync(
                selector,
                new Query<TEntity>(),
                cancellationToken);
        }

        /// <summary>
        /// Returns the minimum value or null for an empty result.
        /// </summary>
        /// <param name="selector">
        /// The value to select.
        /// </param>
        /// <param name="cancellationToken">
        /// The cancellation token.
        /// </param>
        /// <returns>
        /// The minimum value or <see langword="null"/> for an empty selection.
        /// </returns>
        public ValueTask<string?> MinAsync(
            Expression<Func<TEntity, string>> selector,
            CancellationToken cancellationToken)
        {
            return provider.MinAsync(
                selector,
                new Query<TEntity>(),
                cancellationToken);
        }

        /// <summary>
        /// Returns the minimum value or null for an empty result.
        /// </summary>
        /// <param name="predicate">
        /// The filter expression.
        /// </param>
        /// <param name="selector">
        /// The value to select.
        /// </param>
        /// <param name="cancellationToken">
        /// The cancellation token.
        /// </param>
        /// <returns>
        /// The minimum value or <see langword="null"/> for an empty selection.
        /// </returns>
        public ValueTask<long?> MinAsync(
            Expression<Func<TEntity, bool>> predicate,
            Expression<Func<TEntity, long>> selector,
            CancellationToken cancellationToken)
        {
            return provider.MinAsync(
                selector,
                new Query<TEntity>(
                    predicate),
                cancellationToken);
        }

        /// <summary>
        /// Returns the minimum value or null for an empty result.
        /// </summary>
        /// <param name="predicate">
        /// The filter expression.
        /// </param>
        /// <param name="selector">
        /// The value to select.
        /// </param>
        /// <param name="cancellationToken">
        /// The cancellation token.
        /// </param>
        /// <returns>
        /// The minimum value or <see langword="null"/> for an empty selection.
        /// </returns>
        public ValueTask<string?> MinAsync(
            Expression<Func<TEntity, bool>> predicate,
            Expression<Func<TEntity, string>> selector,
            CancellationToken cancellationToken)
        {
            return provider.MinAsync(
                selector,
                new Query<TEntity>(
                    predicate),
                cancellationToken);
        }

        /// <summary>
        /// Returns the only matching entity.
        /// </summary>
        /// <param name="cancellationToken">
        /// The cancellation token.
        /// </param>
        /// <returns>
        /// The only matching result.
        /// </returns>
        /// <exception cref="InvalidOperationException">
        /// The filter matches zero rows or more than one row.
        /// </exception>
        public ValueTask<TEntity> SingleAsync(
            CancellationToken cancellationToken)
        {
            return provider.SingleAsync(
                new Query<TEntity>(),
                cancellationToken);
        }

        /// <summary>
        /// Returns the only matching entity.
        /// </summary>
        /// <param name="predicate">
        /// The filter expression.
        /// </param>
        /// <param name="cancellationToken">
        /// The cancellation token.
        /// </param>
        /// <returns>
        /// The only matching result.
        /// </returns>
        /// <exception cref="InvalidOperationException">
        /// The filter matches zero rows or more than one row.
        /// </exception>
        public ValueTask<TEntity> SingleAsync(
            Expression<Func<TEntity, bool>>? predicate,
            CancellationToken cancellationToken)
        {
            return provider.SingleAsync(
                new Query<TEntity>(
                    predicate),
                cancellationToken);
        }

        /// <summary>
        /// Projects the only matching entity.
        /// </summary>
        /// <typeparam name="TResult">
        /// The projected result type.
        /// </typeparam>
        /// <param name="predicate">
        /// The filter expression.
        /// </param>
        /// <param name="selector">
        /// The value to select.
        /// </param>
        /// <param name="cancellationToken">
        /// The cancellation token.
        /// </param>
        /// <returns>
        /// The only matching result.
        /// </returns>
        /// <exception cref="InvalidOperationException">
        /// The filter matches zero rows or more than one row.
        /// </exception>
        public ValueTask<TResult> SingleAsync<TResult>(
            Expression<Func<TEntity, bool>>? predicate,
            Expression<Func<TEntity, TResult>> selector,
            CancellationToken cancellationToken)
        {
            return provider.SingleAsync(
                new Query<TEntity, TResult>(
                    predicate,
                    selector),
                cancellationToken);
        }

        /// <summary>
        /// Returns the only match or the default value if none exists. Throws if multiple entities match.
        /// </summary>
        /// <param name="cancellationToken">
        /// The cancellation token.
        /// </param>
        /// <returns>
        /// The only match or the default value if there is no match.
        /// </returns>
        /// <exception cref="InvalidOperationException">
        /// More than one row matches the filter.
        /// </exception>
        public ValueTask<TEntity?> SingleOrDefaultAsync(
            CancellationToken cancellationToken)
        {
            return provider.SingleOrDefaultAsync(
                new Query<TEntity>(),
                cancellationToken);
        }

        /// <summary>
        /// Returns the only match or the default value if none exists. Throws if multiple entities match.
        /// </summary>
        /// <param name="predicate">
        /// The filter expression.
        /// </param>
        /// <param name="cancellationToken">
        /// The cancellation token.
        /// </param>
        /// <returns>
        /// The only match or the default value if there is no match.
        /// </returns>
        /// <exception cref="InvalidOperationException">
        /// More than one row matches the filter.
        /// </exception>
        public ValueTask<TEntity?> SingleOrDefaultAsync(
            Expression<Func<TEntity, bool>>? predicate,
            CancellationToken cancellationToken)
        {
            return provider.SingleOrDefaultAsync(
                new Query<TEntity>(
                    predicate),
                cancellationToken);
        }

        /// <summary>
        /// Projects the only match or returns the default value when the filter matches no rows.
        /// </summary>
        /// <typeparam name="TResult">
        /// The projected result type.
        /// </typeparam>
        /// <param name="predicate">
        /// The filter expression.
        /// </param>
        /// <param name="selector">
        /// The value to select.
        /// </param>
        /// <param name="cancellationToken">
        /// The cancellation token.
        /// </param>
        /// <returns>
        /// The only match or the default value if there is no match.
        /// </returns>
        /// <exception cref="InvalidOperationException">
        /// More than one row matches the filter.
        /// </exception>
        public ValueTask<TResult?> SingleOrDefaultAsync<TResult>(
            Expression<Func<TEntity, bool>>? predicate,
            Expression<Func<TEntity, TResult>> selector,
            CancellationToken cancellationToken)
        {
            return provider.SingleOrDefaultAsync(
                new Query<TEntity, TResult>(
                    predicate,
                    selector),
                cancellationToken);
        }

        /// <summary>
        /// Returns matching results.
        /// </summary>
        /// <param name="cancellationToken">
        /// The cancellation token.
        /// </param>
        /// <returns>
        /// An array of matching results, empty when no rows match.
        /// </returns>
        public ValueTask<TEntity[]> ToArrayAsync(
            CancellationToken cancellationToken)
        {
            return provider.ToArrayAsync(
                new Query<TEntity>(),
                cancellationToken);
        }

        /// <summary>
        /// Returns matching results.
        /// </summary>
        /// <param name="predicate">
        /// The filter expression.
        /// </param>
        /// <param name="cancellationToken">
        /// The cancellation token.
        /// </param>
        /// <returns>
        /// An array of matching results, empty when no rows match.
        /// </returns>
        public ValueTask<TEntity[]> ToArrayAsync(
            Expression<Func<TEntity, bool>> predicate,
            CancellationToken cancellationToken)
        {
            return provider.ToArrayAsync(
                new Query<TEntity>(
                    predicate),
                cancellationToken);
        }

        /// <summary>
        /// Returns matching results for the requested page.
        /// </summary>
        /// <param name="limit">
        /// The maximum number of results.
        /// </param>
        /// <param name="offset">
        /// The number of results to skip.
        /// </param>
        /// <param name="cancellationToken">
        /// The cancellation token.
        /// </param>
        /// <returns>
        /// An array of matching results, empty when no rows match.
        /// </returns>
        public ValueTask<TEntity[]> ToArrayAsync(
            int limit,
            int? offset,
            CancellationToken cancellationToken)
        {
            return provider.ToArrayAsync(
                new Query<TEntity>(
                    limit: limit,
                    offset: offset),
                cancellationToken);
        }

        /// <summary>
        /// Returns matching results.
        /// </summary>
        /// <param name="predicate">
        /// The filter expression.
        /// </param>
        /// <param name="ordering">
        /// The sort criterion.
        /// </param>
        /// <param name="cancellationToken">
        /// The cancellation token.
        /// </param>
        /// <returns>
        /// An array of matching results, empty when no rows match.
        /// </returns>
        [OverloadResolutionPriority(-1)]
        public ValueTask<TEntity[]> ToArrayAsync(
            Expression<Func<TEntity, bool>>? predicate,
            IQueryOrder<TEntity> ordering,
            CancellationToken cancellationToken)
        {
            return provider.ToArrayAsync(
                predicate,
                [ordering],
                cancellationToken);
        }

        /// <summary>
        /// Returns matching results.
        /// </summary>
        /// <param name="predicate">
        /// The filter expression.
        /// </param>
        /// <param name="orderings">
        /// The sort criteria.
        /// </param>
        /// <param name="cancellationToken">
        /// The cancellation token.
        /// </param>
        /// <returns>
        /// An array of matching results, empty when no rows match.
        /// </returns>
        public ValueTask<TEntity[]> ToArrayAsync(
            Expression<Func<TEntity, bool>>? predicate,
            IQueryOrder<TEntity>[]? orderings,
            CancellationToken cancellationToken)
        {
            return provider.ToArrayAsync(
                new Query<TEntity>(
                    predicate,
                    orderings),
                cancellationToken);
        }

        /// <summary>
        /// Returns matching results using the selector.
        /// </summary>
        /// <typeparam name="TResult">
        /// The projected result type.
        /// </typeparam>
        /// <param name="predicate">
        /// The filter expression.
        /// </param>
        /// <param name="selector">
        /// The value to select.
        /// </param>
        /// <param name="cancellationToken">
        /// The cancellation token.
        /// </param>
        /// <returns>
        /// An array of matching results, empty when no rows match.
        /// </returns>
        public ValueTask<TResult[]> ToArrayAsync<TResult>(
            Expression<Func<TEntity, bool>>? predicate,
            Expression<Func<TEntity, TResult>> selector,
            CancellationToken cancellationToken)
        {
            return provider.ToArrayAsync(
                new Query<TEntity, TResult>(
                    predicate,
                    selector),
                cancellationToken);
        }

        /// <summary>
        /// Returns matching results for the requested page.
        /// </summary>
        /// <param name="predicate">
        /// The filter expression.
        /// </param>
        /// <param name="limit">
        /// The maximum number of results.
        /// </param>
        /// <param name="offset">
        /// The number of results to skip.
        /// </param>
        /// <param name="cancellationToken">
        /// The cancellation token.
        /// </param>
        /// <returns>
        /// An array of matching results, empty when no rows match.
        /// </returns>
        public ValueTask<TEntity[]> ToArrayAsync(
            Expression<Func<TEntity, bool>>? predicate,
            int? limit,
            int? offset,
            CancellationToken cancellationToken)
        {
            return provider.ToArrayAsync(
                new Query<TEntity>(
                    predicate,
                    limit: limit,
                    offset: offset),
                cancellationToken);
        }

        /// <summary>
        /// Returns matching results for the requested page.
        /// </summary>
        /// <param name="predicate">
        /// The filter expression.
        /// </param>
        /// <param name="ordering">
        /// The sort criterion.
        /// </param>
        /// <param name="limit">
        /// The maximum number of results.
        /// </param>
        /// <param name="offset">
        /// The number of results to skip.
        /// </param>
        /// <param name="cancellationToken">
        /// The cancellation token.
        /// </param>
        /// <returns>
        /// An array of matching results, empty when no rows match.
        /// </returns>
        [OverloadResolutionPriority(-1)]
        public ValueTask<TEntity[]> ToArrayAsync(
            Expression<Func<TEntity, bool>>? predicate,
            IQueryOrder<TEntity> ordering,
            int? limit,
            int? offset,
            CancellationToken cancellationToken)
        {
            return provider.ToArrayAsync(
                predicate,
                [ordering],
                limit,
                offset,
                cancellationToken);
        }

        /// <summary>
        /// Returns matching results for the requested page.
        /// </summary>
        /// <param name="predicate">
        /// The filter expression.
        /// </param>
        /// <param name="orderings">
        /// The sort criteria.
        /// </param>
        /// <param name="limit">
        /// The maximum number of results.
        /// </param>
        /// <param name="offset">
        /// The number of results to skip.
        /// </param>
        /// <param name="cancellationToken">
        /// The cancellation token.
        /// </param>
        /// <returns>
        /// An array of matching results, empty when no rows match.
        /// </returns>
        public ValueTask<TEntity[]> ToArrayAsync(
            Expression<Func<TEntity, bool>>? predicate,
            IQueryOrder<TEntity>[]? orderings,
            int? limit,
            int? offset,
            CancellationToken cancellationToken)
        {
            return provider.ToArrayAsync(
                new Query<TEntity>(
                    predicate,
                    orderings,
                    limit,
                    offset),
                cancellationToken);
        }

        /// <summary>
        /// Returns matching results using the selector for the requested page.
        /// </summary>
        /// <typeparam name="TResult">
        /// The projected result type.
        /// </typeparam>
        /// <param name="predicate">
        /// The filter expression.
        /// </param>
        /// <param name="selector">
        /// The value to select.
        /// </param>
        /// <param name="ordering">
        /// The sort criterion.
        /// </param>
        /// <param name="limit">
        /// The maximum number of results.
        /// </param>
        /// <param name="offset">
        /// The number of results to skip.
        /// </param>
        /// <param name="cancellationToken">
        /// The cancellation token.
        /// </param>
        /// <returns>
        /// An array of matching results, empty when no rows match.
        /// </returns>
        [OverloadResolutionPriority(-1)]
        public ValueTask<TResult[]> ToArrayAsync<TResult>(
            Expression<Func<TEntity, bool>>? predicate,
            Expression<Func<TEntity, TResult>> selector,
            IQueryOrder<TEntity> ordering,
            int? limit,
            int? offset,
            CancellationToken cancellationToken)
        {
            return provider.ToArrayAsync(
                predicate,
                selector,
                [ordering],
                limit,
                offset,
                cancellationToken);
        }

        /// <summary>
        /// Returns matching results using the selector for the requested page.
        /// </summary>
        /// <typeparam name="TResult">
        /// The projected result type.
        /// </typeparam>
        /// <param name="predicate">
        /// The filter expression.
        /// </param>
        /// <param name="selector">
        /// The value to select.
        /// </param>
        /// <param name="orderings">
        /// The sort criteria.
        /// </param>
        /// <param name="limit">
        /// The maximum number of results.
        /// </param>
        /// <param name="offset">
        /// The number of results to skip.
        /// </param>
        /// <param name="cancellationToken">
        /// The cancellation token.
        /// </param>
        /// <returns>
        /// An array of matching results, empty when no rows match.
        /// </returns>
        public ValueTask<TResult[]> ToArrayAsync<TResult>(
            Expression<Func<TEntity, bool>>? predicate,
            Expression<Func<TEntity, TResult>> selector,
            IQueryOrder<TEntity>[]? orderings,
            int? limit,
            int? offset,
            CancellationToken cancellationToken)
        {
            return provider.ToArrayAsync(
                new Query<TEntity, TResult>(
                    predicate,
                    selector,
                    orderings,
                    limit,
                    offset),
                cancellationToken);
        }
    }
}
