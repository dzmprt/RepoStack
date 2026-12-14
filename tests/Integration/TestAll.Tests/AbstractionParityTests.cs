using System.Linq.Expressions;
using RepoStack;
using TestAll.Web.Models;

namespace TestAll.Tests;

public abstract partial class AbstractionContractTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task NullableOrderingMatchesLinqAcrossPagesAndDeletes(bool descending)
    {
        var rows = QueryRows();
        var ordered = (descending ? rows.OrderByDescending(b => b.Subtitle, StringComparer.Ordinal)
            : rows.OrderBy(b => b.Subtitle, StringComparer.Ordinal)).ThenBy(b => b.Id).ToArray();
        IQueryOrder<Book>[] orders = [new QueryOrder<Book, string?>(b => b.Subtitle, descending)];
        return WithRows(rows.Reverse().ToArray(), async (provider, repository, _) =>
        {
            var query = new Query<Book>(InRange, orders, 2, 1);
            var expected = ordered.Skip(1).Take(2).Select(b => b.Id).ToArray();
            Assert.Equal(expected, (await provider.ToArrayAsync(query, Token)).Select(b => b.Id));
            var projection = new Query<Book, string?>(InRange, b => b.Subtitle, orders, 3);
            Assert.Equal(ordered.Select(b => b.Subtitle).Distinct().Take(3),
                await provider.DistinctAsync(projection, Token));
            Assert.Equal(2, await repository.DeleteManyAsync(query, Token));
            Assert.Equal(rows.Select(b => b.Id).Except(expected),
                (await provider.ToArrayAsync(Range, Token)).Select(b => b.Id).Order());
        });
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(6)]
    public Task EntityAndProjectedPagesAgreeAcrossOperations(int offset)
    {
        var rows = QueryRows();
        var page = rows.Skip(offset).Take(2).ToArray();
        return WithRows(rows, async (provider, _, _) =>
        {
            var entities = new Query<Book>(InRange, [ById], 2, offset);
            var values = new Query<Book, long>(InRange, b => b.Pages, [ById], 2, offset);
            var ids = page.Select(b => b.Id).ToArray();
            Assert.Equal(ids, (await provider.ToArrayAsync(entities, Token)).Select(b => b.Id));
            Assert.Equal(ids, (await provider.ToArrayAsync(InRange, [ById], 2, offset, Token)).Select(b => b.Id));
            Assert.Equal(ids, (await provider.DistinctAsync(entities, Token)).Select(b => b.Id));
            Assert.Equal(page.Select(b => b.Pages), await provider.ToArrayAsync(values, Token));
            Assert.Equal(page.Length > 0, await provider.AnyAsync(entities, Token));
            Assert.Equal(page.Length > 0, await provider.AnyAsync(values, Token));
            Assert.Equal(rows.LongLength, await provider.CountAsync(entities, Token));
            Assert.Equal(rows.LongLength, await provider.CountAsync(values, Token));
            Assert.Equal(Start, (await provider.FirstAsync(entities, Token)).Id);
            Assert.Equal(Start, (await provider.FirstOrDefaultAsync(InRange, [ById], 2, offset, Token))?.Id);
            Assert.Equal(page.Min(b => (long?)b.Pages), await provider.MinAsync(b => b.Pages, entities, Token));
            Assert.Equal(page.Max(b => (long?)b.Pages), await provider.MaxAsync(b => b.Pages, entities, Token));
            Assert.Equal(page.FirstOrDefault()?.Genre, await provider.MinAsync(b => b.Genre, entities, Token));
            Assert.Equal(page.FirstOrDefault()?.Genre, await provider.MaxAsync(b => b.Genre, entities, Token));
        });
    }

    [Fact]
    public Task NullProjectionIsDifferentFromMissingRow() =>
        WithRows(QueryRows(), async (provider, _, _) =>
        {
            var one = new Query<Book, string?>(b => b.Id == Start, b => b.Subtitle);
            Assert.Null(await provider.FirstAsync(one, Token));
            Assert.Null(await provider.SingleAsync(one, Token));
            Assert.True(await provider.AnyAsync(one, Token));
            Assert.Equal(1, await provider.CountAsync(one, Token));
            var all = new Query<Book, string?>(InRange, b => b.Subtitle, [ById]);
            Assert.Equal(new string?[] { null, "BETA", "GAMMA", "" }, await provider.DistinctAsync(all, Token));
        });

    [Fact]
    public Task EmptyResultHasConsistentDefaultsAndExceptions() =>
        WithRows([], async (provider, _, _) =>
        {
            var values = new Query<Book, int>(InRange, b => b.Id);
            Assert.False(await provider.AnyAsync(InRange, Token));
            Assert.Equal(0, await provider.CountAsync(InRange, Token));
            Assert.Null(await provider.FirstOrDefaultAsync(InRange, Token));
            Assert.Null(await provider.SingleOrDefaultAsync(InRange, Token));
            Assert.Equal(0, await provider.FirstOrDefaultAsync(values, Token));
            Assert.Equal(0, await provider.SingleOrDefaultAsync(values, Token));
            await Assert.ThrowsAsync<InvalidOperationException>(() => provider.FirstAsync(InRange, Token).AsTask());
            await Assert.ThrowsAsync<InvalidOperationException>(() => provider.SingleAsync(InRange, Token).AsTask());
            await Assert.ThrowsAsync<InvalidOperationException>(() => provider.FirstAsync(values, Token).AsTask());
            await Assert.ThrowsAsync<InvalidOperationException>(() => provider.SingleAsync(values, Token).AsTask());
        });

    [Fact]
    public Task RepeatedBeginAndRollbackPreserveTheOriginalTransaction() =>
        WithRows([], async (provider, repository, transactions) =>
        {
            await transactions.CommitTransactionIfExistsAsync(Token);
            await transactions.BeginTransactionIfNotExistsAsync(Token);
            await repository.AddAsync(BookAt(0), Token);
            await transactions.BeginTransactionIfNotExistsAsync(Token);
            Assert.True(transactions.IsTransactionStarted);
            Assert.Equal(1, await provider.CountAsync(Range, Token));
            Assert.Equal(1, await repository.UpdateAsync(BookAt(0, pages: 22), Token));
            Assert.Equal(22, (await provider.SingleAsync(Range, Token)).Pages);
            await transactions.RollbackTransactionIfExistsAsync();
            await transactions.RollbackTransactionIfExistsAsync();
            Assert.False(transactions.IsTransactionStarted);
            Assert.False(await provider.AnyAsync(Range, Token));
            await AssertPersisted();
        });

    [Fact]
    public Task CancelledTransactionCallsLeaveStateUnchanged() =>
        WithRows([], async (provider, repository, transactions) =>
        {
            var cancelled = new CancellationToken(canceled: true);
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                transactions.CommitTransactionIfExistsAsync(cancelled).AsTask());
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                transactions.BeginTransactionIfNotExistsAsync(cancelled).AsTask());
            Assert.False(transactions.IsTransactionStarted);
            await transactions.BeginTransactionIfNotExistsAsync(Token);
            await repository.AddAsync(BookAt(0), Token);
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                transactions.BeginTransactionIfNotExistsAsync(cancelled).AsTask());
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                transactions.CommitTransactionIfExistsAsync(cancelled).AsTask());
            Assert.True(transactions.IsTransactionStarted);
            Assert.True(await provider.AnyAsync(Range, Token));
            await transactions.RollbackTransactionIfExistsAsync();
            await AssertPersisted();
        });

    [Fact]
    public Task MissingQueryIsRejectedBeforeExecution() =>
        WithRows([], async (provider, repository, _) =>
        {
            IQuery<Book> missing = null!;
            IQuery<Book, int> missingProjection = null!;
            await Assert.ThrowsAsync<ArgumentNullException>(() => provider.DistinctAsync(missing, Token).AsTask());
            await Assert.ThrowsAsync<ArgumentNullException>(() => provider.DistinctAsync(missingProjection, Token).AsTask());
            await Assert.ThrowsAsync<ArgumentNullException>(() => repository.DeleteAsync(missing, Token).AsTask());
            await Assert.ThrowsAsync<ArgumentNullException>(() => repository.DeleteManyAsync(missing, Token).AsTask());
        });

    [Fact]
    public Task MissingSelectorIsRejectedBeforeApplyingCustomProjection() =>
        WithRows([], async (provider, _, _) =>
        {
            var query = new MissingSelectorQuery();
            await Assert.ThrowsAsync<ArgumentNullException>(() => provider.ToArrayAsync(query, Token).AsTask());
            await Assert.ThrowsAsync<ArgumentNullException>(() => provider.DistinctAsync(query, Token).AsTask());
            await Assert.ThrowsAsync<ArgumentNullException>(() => provider.FirstAsync(query, Token).AsTask());
            await Assert.ThrowsAsync<ArgumentNullException>(() => provider.FirstOrDefaultAsync(query, Token).AsTask());
            await Assert.ThrowsAsync<ArgumentNullException>(() => provider.SingleAsync(query, Token).AsTask());
            await Assert.ThrowsAsync<ArgumentNullException>(() => provider.SingleOrDefaultAsync(query, Token).AsTask());
            await Assert.ThrowsAsync<ArgumentNullException>(() => provider.CountAsync(query, Token).AsTask());
            await Assert.ThrowsAsync<ArgumentNullException>(() => provider.AnyAsync(query, Token).AsTask());
        });

    private sealed class MissingSelectorQuery : IQuery<Book, int>
    {
        public Expression<Func<Book, int>> Selector => null!;
        public Expression<Func<Book, bool>> Predicate => InRange;
        public IReadOnlyList<IQueryOrder<Book>> Orderings => [];
        public int? Limit => null;
        public int? Offset => null;
        public IQueryable<int> ApplyQuery(IQueryable<Book> source) => throw new InvalidOperationException();
    }

    [Fact]
    public Task CustomProjectionDeduplicatesByValueBeforePaging() =>
        WithRows(QueryRows(), async (provider, _, _) =>
        {
            var query = new CustomYearQuery();
            Assert.Equal(6, await provider.CountAsync(query, Token));
            Assert.Equal([0, 1], (await provider.ToArrayAsync(query, Token)).Select(b => b.Year));
            Assert.Equal([1, 2], (await provider.DistinctAsync(query, Token)).Select(b => b.Year));
        });

    private sealed class CustomYearQuery : IQuery<Book, YearDto>
    {
        public Expression<Func<Book, YearDto>> Selector => b => new YearDto { Year = b.Year };
        public Expression<Func<Book, bool>> Predicate => InRange;
        public IReadOnlyList<IQueryOrder<Book>> Orderings => [ById];
        public int? Limit => 2;
        public int? Offset => 1;

        public IQueryable<YearDto> ApplyQuery(IQueryable<Book> source) =>
            source.Where(Predicate).OrderBy(b => b.Id).Skip(1).Take(2).Select(Selector);
    }

    [Fact]
    public Task PartialEntityProjectionDeduplicatesBySelectedValues() =>
        WithRows(QueryRows(), async (provider, _, _) =>
        {
            var query = new Query<Book, Book>(InRange,
                b => new Book { Title = b.Genre, Genre = b.Genre, Year = b.Year }, [ById], 2, 1);
            Assert.Equal([1, 2], (await provider.DistinctAsync(query, Token)).Select(b => b.Year));
        });

    [Fact]
    public Task PreCancelledReadsStopBeforeReturningResults() =>
        WithRows([BookAt(0)], async (provider, _, _) =>
        {
            var token = new CancellationToken(canceled: true);
            var query = new Query<Book, int>(InRange, b => b.Year, [ById], 1);
            Func<Task>[] reads =
            [
                () => provider.ToArrayAsync(Range, token).AsTask(),
                () => provider.ToArrayAsync(query, token).AsTask(),
                () => provider.DistinctAsync(Range, token).AsTask(),
                () => provider.DistinctAsync(query, token).AsTask(),
                () => provider.FirstAsync(Range, token).AsTask(),
                () => provider.FirstOrDefaultAsync(query, token).AsTask(),
                () => provider.SingleAsync(Range, token).AsTask(),
                () => provider.SingleOrDefaultAsync(query, token).AsTask(),
                () => provider.CountAsync(Range, token).AsTask(),
                () => provider.AnyAsync(query, token).AsTask(),
                () => provider.MinAsync(b => b.Pages, Range, token).AsTask(),
                () => provider.MaxAsync(b => b.Genre, Range, token).AsTask()
            ];
            foreach (var read in reads)
                await Assert.ThrowsAnyAsync<OperationCanceledException>(read);
        });

    [Fact]
    public Task ReplacingNullableValuesAndRestoringThemCountsOnlyChanges() =>
        WithRows([BookAt(0), BookAt(1)], async (provider, repository, transactions) =>
        {
            await transactions.BeginTransactionIfNotExistsAsync(Token);
            Assert.Equal(1, await repository.UpdateAsync(BookAt(0, subtitle: "BETA"), Token));
            Assert.Equal(1, await repository.UpsertManyAsync([BookAt(0, subtitle: "BETA"), BookAt(1, subtitle: "")], Token));
            Assert.Equal(2, await repository.UpdateManyAsync([BookAt(0), BookAt(1)], Token));
            Assert.Equal(0, await repository.UpsertAsync(BookAt(1), Token));
            await transactions.CommitTransactionIfExistsAsync(Token);
            Assert.All(await provider.ToArrayAsync(Range, Token), row => Assert.Null(row.Subtitle));
        });
}
