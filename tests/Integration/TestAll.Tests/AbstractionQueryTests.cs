using System.Linq.Expressions;
using RepoStack;
using TestAll.Web.Models;

namespace TestAll.Tests;

public abstract partial class AbstractionContractTests
{
    private static readonly int[] Years = [0, 2];
    private static readonly string?[] Subtitles = [null, "BETA"];
    private static readonly int[] Empty = [];

    private static readonly IReadOnlyDictionary<string, Expression<Func<Book, bool>>> Predicates =
        new Dictionary<string, Expression<Func<Book, bool>>>
        {
            ["null-or-empty"] = b => string.IsNullOrEmpty(b.Subtitle),
            ["null-or-whitespace"] = b => string.IsNullOrWhiteSpace(b.Subtitle),
            ["negated-equality"] = b => !(b.Subtitle == "BETA"),
            ["string-methods"] = b => b.Title.Trim().ToLower().Contains("beta"),
            ["column-membership"] = b => Years.Contains(b.Year) && !Empty.Contains(b.AuthorId),
            ["negative-division"] = b => (b.Pages - 12) / 5 == -1,
            ["inclusive-range"] = book => book.Pages >= 4 && book.Pages <= 13,
            ["logical-and-or-not"] = book => !(book.Year == 0 || book.Year == 2 && book.Pages < 15),
            ["integral-xor"] = b => (b.Pages ^ 3L) > 5,
            ["boolean-xor"] = book => (book.Year == 0) ^ (book.Pages <= 7),
            ["column-comparison"] = book => book.Year == book.AuthorId,
            ["arithmetic"] = book => ((book.Pages + 6 - 2) * 2 / 3) % 4 == 2,
            ["bitwise"] = book => ((~book.Year & 3) | 4) == 5,
            ["widening"] = book => (long)book.Year * 3_000_000_000L > 3_000_000_000L,
            ["decimal-cast"] = book => (int)(book.Price - 2.5m) == -1,
            ["nullable-column-equality"] = book => book.Subtitle == (book.Year == 0 ? null : "BETA"),
            ["conditional"] = book => (book.Year == 0 ? book.Pages : 20) < 5,
            ["coalesce"] = book => (book.Subtitle ?? "MISSING") == "MISSING",
            ["string-affixes-and-length"] = book =>
                book.Title.StartsWith("ALPHAB") && book.Title.EndsWith("BETA") && book.Title.Length == 9,
            ["empty-membership"] = book => Empty.Contains(book.Year),
            ["nullable-membership"] = book => Subtitles.Contains(book.Subtitle),
            ["negated-membership"] = book => !Subtitles.Contains(book.Subtitle),
            ["nested-any"] = book => Years.Any(year => year == book.Year)
        };

    public static IEnumerable<object[]> PredicateCases => Predicates.Keys.Select(name => new object[] { name });

    [Theory]
    [MemberData(nameof(PredicateCases))]
    public Task PredicateMatchesLinqToObjects(string scenario)
    {
        var rows = QueryRows();
        var predicate = Predicates[scenario];
        var expected = rows.Where(predicate.Compile()).Select(book => book.Id).Order().ToArray();
        return WithRows(rows, async (provider, _, _) =>
        {
            var actual = await provider.ToArrayAsync(
                new Query<Book>(InTestRange(predicate)), Token);
            Assert.Equal(expected, actual.Select(book => book.Id).Order());
        });
    }

    private static Expression<Func<Book, bool>> InTestRange(Expression<Func<Book, bool>> predicate)
    {
        var body = new ReplaceParameter(InRange.Parameters[0], predicate.Parameters[0]).Visit(InRange.Body);
        return Expression.Lambda<Func<Book, bool>>(Expression.AndAlso(body, predicate.Body), predicate.Parameters);
    }

    private sealed class ReplaceParameter(ParameterExpression from, ParameterExpression to) : ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node) => node == from ? to : node;
    }

    private static readonly IReadOnlyDictionary<string, Func<IProvider<Book>, Book[], Task>> Projections =
        new Dictionary<string, Func<IProvider<Book>, Book[], Task>>
        {
            ["null-equality"] = Projection(b => b.Subtitle == "BETA"),
            ["null-inequality"] = Projection(b => b.Subtitle != "BETA"),
            ["null-or-empty"] = Projection(b => string.IsNullOrEmpty(b.Subtitle)),
            ["nullable-string"] = Projection(b => b.Subtitle),
            ["nullable-number"] = Projection(b => b.Year == 0 ? (long?)null : b.Pages),
            ["constant"] = Projection(b => 42),
            ["string-methods"] = Projection(b => b.Title.ToLower().Trim().ToUpper()),
            ["arithmetic"] = Projection(book => -(book.Pages + 3) * 2 % 7),
            ["integral-division"] = Projection(book => (book.Pages - 9_007_199_254_740_999L) / 3),
            ["widening"] = Projection(book => (double)book.Pages + 0.5),
            ["decimal-cast"] = Projection(book => (int)(book.Price - 2.5m)),
            ["boolean"] = Projection(book => book.Year > 0 && book.Subtitle != null),
            ["bitwise"] = Projection(book => book.Pages ^ 3L),
            ["concatenation"] = Projection(book => book.Title + book.Subtitle),
            ["anonymous"] = Projection(book => new { book.Year, Length = book.Title.Length, book.Subtitle }),
            ["constructor"] = Projection(book => new BookProjection(book.Year, book.Pages)),
            ["repeated-column"] = Projection(book => new { Original = book.Pages, Copy = book.Pages, Adjusted = book.Pages + 1 })
        };

    public sealed class YearDto
    {
        public int Year { get; set; }
    }

    [Fact]
    public Task PagedDtoDistinctUsesProjectedValues() =>
        WithRows(QueryRows(), async (provider, _, _) =>
        {
            var page = await provider.DistinctAsync(new Query<Book, YearDto>(
                InRange, book => new YearDto { Year = book.Year }, [ById], 2, 1), Token);
            Assert.Equal([1, 2], page.Select(dto => dto.Year));
        });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task PagingBreaksTiesByKey(bool orderByYear) =>
        WithRows(QueryRows().Reverse().ToArray(), async (provider, _, _) =>
        {
            IQueryOrder<Book>[] orders = orderByYear ? [new QueryOrder<Book, int>(b => b.Year)] : [];
            var entities = new Query<Book>(InRange, orders, 3, 1);
            var ids = new Query<Book, int>(InRange, b => b.Id, orders, 3, 1);
            Assert.Equal(Start, (await provider.FirstAsync(entities, Token)).Id);
            Assert.Equal(Start, (await provider.FirstOrDefaultAsync(entities, Token))?.Id);
            Assert.Equal(Start, await provider.FirstAsync(ids, Token));
            Assert.Equal(Start, await provider.FirstOrDefaultAsync(ids, Token));
            var page = await provider.ToArrayAsync(ids, Token);
            Assert.Equal([Start + 1, Start + 2, Start + 3], page);
        });

    public sealed record BookProjection(int Year, long Pages);

    private static Func<IProvider<Book>, Book[], Task> Projection<TResult>(
        Expression<Func<Book, TResult>> selector) =>
        async (provider, rows) =>
        {
            var expected = rows.OrderBy(book => book.Id).Select(selector.Compile()).ToArray();
            Assert.Equal(expected, await provider.ToArrayAsync(new Query<Book, TResult>(InRange, selector, [ById]), Token));
        };

    public static IEnumerable<object[]> ProjectionCases => Projections.Keys.Select(name => new object[] { name });

    [Theory]
    [MemberData(nameof(ProjectionCases))]
    public Task ProjectionMatchesLinqToObjects(string scenario)
    {
        var rows = QueryRows();
        return WithRows(rows, (provider, _, _) => Projections[scenario](provider, rows));
    }

    [Theory]
    [InlineData(2, null)]
    [InlineData(null, 2)]
    [InlineData(2, 1)]
    [InlineData(2, 10)]
    public Task PaginationAppliesAfterFilteringAndOrdering(int? limit, int? offset)
    {
        var rows = QueryRows();
        IQueryOrder<Book>[] orders = [new QueryOrder<Book, int>(book => book.Year, descending: true), ById];
        var filter = InTestRange(book => book.Pages > 0);
        var expected = rows.Where(book => book.Pages > 0).OrderByDescending(book => book.Year)
            .ThenBy(book => book.Id).Skip(offset ?? 0).Take(limit ?? rows.Length).Select(book => book.Id).ToArray();
        return WithRows(rows, async (provider, _, _) =>
        {
            Assert.Equal(expected, await provider.ToArrayAsync(
                new Query<Book, int>(filter, book => book.Id, orders, limit, offset), Token));
        });
    }

    [Fact]
    public Task DistinctProjectionDeduplicatesBeforePagination() =>
        WithRows(QueryRows(), async (provider, _, _) =>
        {
            var byYear = new QueryOrder<Book, int>(book => book.Year);
            Assert.Equal(new[] { 1, 2 }, await provider.DistinctAsync(
                new Query<Book, int>(InRange, book => book.Year, [byYear], limit: 2, offset: 1), Token));
        });

    [Fact]
    public Task FirstPreservesOrderingButIgnoresPagination() =>
        WithRows(QueryRows(), async (provider, _, _) =>
        {
            IQueryOrder<Book>[] orders = [new QueryOrder<Book, long>(book => book.Pages, descending: true), ById];
            var projected = new Query<Book, long>(InRange, book => book.Pages, orders, limit: 1, offset: 99);
            Assert.Equal(16L, await provider.FirstAsync(projected, Token));
        });

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public Task SingleChecksCardinalityBeforePagination(int count) =>
        WithRows(QueryRows(), async (provider, _, _) =>
        {
            Expression<Func<Book, bool>> filter = book => book.Id >= Start && book.Id < Start + count;
            var projected = new Query<Book, string>(filter, book => book.Title, [ById], limit: 1, offset: 99);
            if (count == 1)
            {
                Assert.Equal("ALPHA", await provider.SingleAsync(projected, Token));
                Assert.Equal("ALPHA", await provider.SingleOrDefaultAsync(projected, Token));
            }
            else
            {
                await Assert.ThrowsAsync<InvalidOperationException>(() => provider.SingleAsync(projected, Token).AsTask());
                if (count == 0)
                {
                    Assert.Null(await provider.SingleOrDefaultAsync(projected, Token));
                }
                else
                {
                    await Assert.ThrowsAsync<InvalidOperationException>(() => provider.SingleOrDefaultAsync(projected, Token).AsTask());
                }
            }
        });

    [Fact]
    public Task ExtremaHandleEmptyAndNonEmptySubsetsWithoutStringOrderingAssumptions() =>
        WithRows(QueryRows(), async (provider, _, _) =>
        {
            var subset = new Query<Book>(InTestRange(book => book.Year == 1));
            var one = new Query<Book>(book => book.Id == Start + 1);
            var empty = new Query<Book>(InTestRange(book => book.Year == -1));
            Assert.Equal(7L, await provider.MinAsync(book => book.Pages, subset, Token));
            Assert.Equal(10L, await provider.MaxAsync(book => book.Pages, subset, Token));
            Assert.Equal("ALPHABETA", await provider.MinAsync(book => book.Title, one, Token));
            Assert.Equal("ALPHABETA", await provider.MaxAsync(book => book.Title, one, Token));
            Assert.Null(await provider.MinAsync(book => book.Pages, empty, Token));
            Assert.Null(await provider.MaxAsync(book => book.Pages, empty, Token));
            Assert.Null(await provider.MinAsync(book => book.Title, empty, Token));
            Assert.Null(await provider.MaxAsync(book => book.Title, empty, Token));
        });

    [Fact]
    public Task CountPreservesCustomFilteringButIgnoresDeclaredPagination() =>
        WithRows(QueryRows(), async (provider, _, _) =>
        {
            Assert.Equal(4L, await provider.CountAsync(new CustomBookQuery(), Token));
        });

    [Fact]
    public Task CountSkipsOrderingAndProjectionForDerivedQueries() =>
        WithRows(QueryRows(), async (provider, _, _) =>
        {
            Assert.Equal(6, await provider.CountAsync(new CountBooks(), Token));
            Assert.Equal(6, await provider.CountAsync(new CountYears(), Token));
        });

    private sealed class CountBooks() : Query<Book>(InRange, [new UnusedOrder()], 1, 12);
    private sealed class CountYears() : Query<Book, int>(InRange, b => b.Year, [new UnusedOrder()], 1, 12);

    private sealed class UnusedOrder : IQueryOrder<Book>
    {
        public IOrderedQueryable<Book> Apply(IQueryable<Book> source) =>
            throw new InvalidOperationException("Count must ignore ordering.");

        public IOrderedQueryable<Book> ApplyThen(IOrderedQueryable<Book> source) =>
            throw new InvalidOperationException("Count must ignore ordering.");
    }

    private sealed class CustomBookQuery : IQuery<Book>
    {
        public Expression<Func<Book, bool>> Predicate => InRange;
        public IReadOnlyList<IQueryOrder<Book>> Orderings => [ById];
        public int? Limit => 2;
        public int? Offset => 1;

        public IQueryable<Book> ApplyQuery(IQueryable<Book> source) =>
            source.Where(Predicate).Where(book => book.Pages >= 7).OrderBy(book => book.Id).Skip(1).Take(2);
    }

}
