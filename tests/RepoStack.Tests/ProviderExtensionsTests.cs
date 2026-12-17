using System.Linq.Expressions;
using System.Runtime.CompilerServices;
using Xunit;

namespace RepoStack.Tests;

public sealed class ProviderExtensionsTests
{
    private readonly RecordingProvider provider = new();
    private readonly CancellationToken token = new(canceled: true);
    private readonly Expression<Func<string, bool>> filter = s => s.Length > 2;
    private readonly Expression<Func<string, int>> project = s => s.Length;
    private readonly Expression<Func<string, long>> number = s => s.Length;
    private readonly Expression<Func<string, string>> text = s => s.ToUpperInvariant();
    private readonly IQueryOrder<string> order = new QueryOrder<string, int>(s => s.Length);
    private readonly IQueryOrder<string>[] orders =
        [new QueryOrder<string, int>(s => s.Length), new QueryOrder<string, string>(s => s, true)];

    private void Verify(string operation, Expression<Func<string, bool>>? predicate = null,
        LambdaExpression? selector = null, IQueryOrder<string>[]? orderings = null,
        int? limit = null, int? offset = null)
    {
        var call = Assert.Single(provider.Calls);
        provider.Calls.Clear();
        Assert.Equal(operation, call.Operation);
        Assert.Equal(token, call.Token);
        Assert.Same(predicate, call.Query.Predicate);
        Assert.Same(selector, call.Selector);
        Assert.Equal(orderings ?? [], call.Query.Orderings);
        Assert.Equal(limit, call.Query.Limit);
        Assert.Equal(offset, call.Query.Offset);
    }

    [Fact]
    public async Task AnyAsyncForwardsQueryAndCancellation()
    {
        await provider.AnyAsync(token);
        Verify(nameof(IProvider<string>.AnyAsync));
        await provider.AnyAsync(filter, token);
        Verify(nameof(IProvider<string>.AnyAsync), predicate: filter);
    }

    [Fact]
    public async Task CountAsyncForwardsQueryAndCancellation()
    {
        await provider.CountAsync(token);
        Verify(nameof(IProvider<string>.CountAsync));
        await provider.CountAsync(filter, token);
        Verify(nameof(IProvider<string>.CountAsync), predicate: filter);
    }

    [Fact]
    public async Task DistinctAsyncForwardsQueryAndCancellation()
    {
        await provider.DistinctAsync(token);
        Verify(nameof(IProvider<string>.DistinctAsync));
        await provider.DistinctAsync(filter, token);
        Verify(nameof(IProvider<string>.DistinctAsync), predicate: filter);
        await provider.DistinctAsync(filter, project, token);
        Verify(nameof(IProvider<string>.DistinctAsync), predicate: filter, selector: project);
        await provider.DistinctAsync(filter, project, order, 7, 3, token);
        Verify(nameof(IProvider<string>.DistinctAsync), predicate: filter, selector: project, orderings: [order], limit: 7, offset: 3);
        await provider.DistinctAsync(filter, project, orders, 7, 3, token);
        Verify(nameof(IProvider<string>.DistinctAsync), predicate: filter, selector: project, orderings: orders, limit: 7, offset: 3);
    }

    [Fact]
    public async Task FirstAsyncForwardsQueryAndCancellation()
    {
        await provider.FirstAsync(token);
        Verify(nameof(IProvider<string>.FirstAsync));
        await provider.FirstAsync(filter, token);
        Verify(nameof(IProvider<string>.FirstAsync), predicate: filter);
        await provider.FirstAsync(filter, order, token);
        Verify(nameof(IProvider<string>.FirstAsync), predicate: filter, orderings: [order]);
        await provider.FirstAsync(filter, orders, token);
        Verify(nameof(IProvider<string>.FirstAsync), predicate: filter, orderings: orders);
        await provider.FirstAsync(filter, project, token);
        Verify(nameof(IProvider<string>.FirstAsync), predicate: filter, selector: project);
        await provider.FirstAsync(filter, project, order, token);
        Verify(nameof(IProvider<string>.FirstAsync), predicate: filter, selector: project, orderings: [order]);
        await provider.FirstAsync(filter, project, orders, token);
        Verify(nameof(IProvider<string>.FirstAsync), predicate: filter, selector: project, orderings: orders);
    }

    [Fact]
    public async Task FirstOrDefaultAsyncForwardsQueryAndCancellation()
    {
        await provider.FirstOrDefaultAsync(token);
        Verify(nameof(IProvider<string>.FirstOrDefaultAsync));
        await provider.FirstOrDefaultAsync(filter, token);
        Verify(nameof(IProvider<string>.FirstOrDefaultAsync), predicate: filter);
        await provider.FirstOrDefaultAsync(filter, order, token);
        Verify(nameof(IProvider<string>.FirstOrDefaultAsync), predicate: filter, orderings: [order]);
        await provider.FirstOrDefaultAsync(filter, orders, token);
        Verify(nameof(IProvider<string>.FirstOrDefaultAsync), predicate: filter, orderings: orders);
        await provider.FirstOrDefaultAsync(filter, project, token);
        Verify(nameof(IProvider<string>.FirstOrDefaultAsync), predicate: filter, selector: project);
        await provider.FirstOrDefaultAsync(filter, project, order, token);
        Verify(nameof(IProvider<string>.FirstOrDefaultAsync), predicate: filter, selector: project, orderings: [order]);
        await provider.FirstOrDefaultAsync(filter, project, orders, token);
        Verify(nameof(IProvider<string>.FirstOrDefaultAsync), predicate: filter, selector: project, orderings: orders);
    }

    [Fact]
    public async Task MaxAsyncForwardsQueryAndCancellation()
    {
        await provider.MaxAsync(number, token);
        Verify(nameof(IProvider<string>.MaxAsync), selector: number);
        await provider.MaxAsync(text, token);
        Verify(nameof(IProvider<string>.MaxAsync), selector: text);
        await provider.MaxAsync(filter, number, token);
        Verify(nameof(IProvider<string>.MaxAsync), predicate: filter, selector: number);
        await provider.MaxAsync(filter, text, token);
        Verify(nameof(IProvider<string>.MaxAsync), predicate: filter, selector: text);
    }

    [Fact]
    public async Task MinAsyncForwardsQueryAndCancellation()
    {
        await provider.MinAsync(number, token);
        Verify(nameof(IProvider<string>.MinAsync), selector: number);
        await provider.MinAsync(text, token);
        Verify(nameof(IProvider<string>.MinAsync), selector: text);
        await provider.MinAsync(filter, number, token);
        Verify(nameof(IProvider<string>.MinAsync), predicate: filter, selector: number);
        await provider.MinAsync(filter, text, token);
        Verify(nameof(IProvider<string>.MinAsync), predicate: filter, selector: text);
    }

    [Fact]
    public async Task SingleAsyncForwardsQueryAndCancellation()
    {
        await provider.SingleAsync(token);
        Verify(nameof(IProvider<string>.SingleAsync));
        await provider.SingleAsync(filter, token);
        Verify(nameof(IProvider<string>.SingleAsync), predicate: filter);
        await provider.SingleAsync(filter, project, token);
        Verify(nameof(IProvider<string>.SingleAsync), predicate: filter, selector: project);
    }

    [Fact]
    public async Task SingleOrDefaultAsyncForwardsQueryAndCancellation()
    {
        await provider.SingleOrDefaultAsync(token);
        Verify(nameof(IProvider<string>.SingleOrDefaultAsync));
        await provider.SingleOrDefaultAsync(filter, token);
        Verify(nameof(IProvider<string>.SingleOrDefaultAsync), predicate: filter);
        await provider.SingleOrDefaultAsync(filter, project, token);
        Verify(nameof(IProvider<string>.SingleOrDefaultAsync), predicate: filter, selector: project);
    }

    [Fact]
    public async Task ToArrayAsyncForwardsQueryAndCancellation()
    {
        await provider.ToArrayAsync(token);
        Verify(nameof(IProvider<string>.ToArrayAsync));
        await provider.ToArrayAsync(filter, token);
        Verify(nameof(IProvider<string>.ToArrayAsync), predicate: filter);
        await provider.ToArrayAsync(7, 3, token);
        Verify(nameof(IProvider<string>.ToArrayAsync), limit: 7, offset: 3);
        await provider.ToArrayAsync(filter, order, token);
        Verify(nameof(IProvider<string>.ToArrayAsync), predicate: filter, orderings: [order]);
        await provider.ToArrayAsync(filter, orders, token);
        Verify(nameof(IProvider<string>.ToArrayAsync), predicate: filter, orderings: orders);
        await provider.ToArrayAsync(filter, project, token);
        Verify(nameof(IProvider<string>.ToArrayAsync), predicate: filter, selector: project);
        await provider.ToArrayAsync(filter, 7, 3, token);
        Verify(nameof(IProvider<string>.ToArrayAsync), predicate: filter, limit: 7, offset: 3);
        await provider.ToArrayAsync(filter, order, 7, 3, token);
        Verify(nameof(IProvider<string>.ToArrayAsync), predicate: filter, orderings: [order], limit: 7, offset: 3);
        await provider.ToArrayAsync(filter, orders, 7, 3, token);
        Verify(nameof(IProvider<string>.ToArrayAsync), predicate: filter, orderings: orders, limit: 7, offset: 3);
        await provider.ToArrayAsync(filter, project, order, 7, 3, token);
        Verify(nameof(IProvider<string>.ToArrayAsync), predicate: filter, selector: project, orderings: [order], limit: 7, offset: 3);
        await provider.ToArrayAsync(filter, project, orders, 7, 3, token);
        Verify(nameof(IProvider<string>.ToArrayAsync), predicate: filter, selector: project, orderings: orders, limit: 7, offset: 3);
    }

    private sealed record Call(string Operation, IQueryOptions<string> Query, LambdaExpression? Selector,
        CancellationToken Token);

    private sealed class RecordingProvider : IProvider<string>
    {
        public List<Call> Calls { get; } = [];

        private ValueTask<T> Record<T>(IQueryOptions<string> query, CancellationToken token,
            LambdaExpression? selector = null, [CallerMemberName] string operation = "")
        {
            Calls.Add(new Call(operation, query, selector, token));
            return default;
        }

        public ValueTask<bool> AnyAsync(IQuery<string> query, CancellationToken token)
            => Record<bool>(query, token);

        public ValueTask<bool> AnyAsync<TResult>(IQuery<string, TResult> query, CancellationToken token)
            => Record<bool>(query, token, query.Selector);

        public ValueTask<long> CountAsync(IQuery<string> query, CancellationToken token)
            => Record<long>(query, token);

        public ValueTask<long> CountAsync<TResult>(IQuery<string, TResult> query, CancellationToken token)
            => Record<long>(query, token, query.Selector);

        public ValueTask<string[]> DistinctAsync(IQuery<string> query, CancellationToken token)
            => Record<string[]>(query, token);

        public ValueTask<TResult[]> DistinctAsync<TResult>(IQuery<string, TResult> query, CancellationToken token)
            => Record<TResult[]>(query, token, query.Selector);

        public ValueTask<string> FirstAsync(IQuery<string> query, CancellationToken token)
            => Record<string>(query, token);

        public ValueTask<TResult> FirstAsync<TResult>(IQuery<string, TResult> query, CancellationToken token)
            => Record<TResult>(query, token, query.Selector);

        public ValueTask<string?> FirstOrDefaultAsync(IQuery<string> query, CancellationToken token)
            => Record<string?>(query, token);

        public ValueTask<TResult?> FirstOrDefaultAsync<TResult>(IQuery<string, TResult> query, CancellationToken token)
            => Record<TResult?>(query, token, query.Selector);

        public ValueTask<long?> MaxAsync(Expression<Func<string, long>> selector, IQuery<string> query, CancellationToken token)
            => Record<long?>(query, token, selector);

        public ValueTask<string?> MaxAsync(Expression<Func<string, string>> selector, IQuery<string> query, CancellationToken token)
            => Record<string?>(query, token, selector);

        public ValueTask<string?> MinAsync(Expression<Func<string, string>> selector, IQuery<string> query, CancellationToken token)
            => Record<string?>(query, token, selector);

        public ValueTask<long?> MinAsync(Expression<Func<string, long>> selector, IQuery<string> query, CancellationToken token)
            => Record<long?>(query, token, selector);

        public ValueTask<string> SingleAsync(IQuery<string> query, CancellationToken token)
            => Record<string>(query, token);

        public ValueTask<TResult> SingleAsync<TResult>(IQuery<string, TResult> query, CancellationToken token)
            => Record<TResult>(query, token, query.Selector);

        public ValueTask<string?> SingleOrDefaultAsync(IQuery<string> query, CancellationToken token)
            => Record<string?>(query, token);

        public ValueTask<TResult?> SingleOrDefaultAsync<TResult>(IQuery<string, TResult> query, CancellationToken token)
            => Record<TResult?>(query, token, query.Selector);

        public ValueTask<string[]> ToArrayAsync(IQuery<string> query, CancellationToken token)
            => Record<string[]>(query, token);

        public ValueTask<TResult[]> ToArrayAsync<TResult>(IQuery<string, TResult> query, CancellationToken token)
            => Record<TResult[]>(query, token, query.Selector);
    }
}
