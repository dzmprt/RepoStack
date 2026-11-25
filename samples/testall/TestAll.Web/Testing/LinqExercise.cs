using RepoStack;
using TestAll.Web.Models;

namespace TestAll.Web.Testing;

public sealed class LinqExercise
{
    public async Task<NullableBooleanValueResponse> RunSqlServerNullableBooleanValueAsync(
        IProvider<Book> provider,
        CancellationToken cancellationToken)
    {
        var projected = await provider.ToArrayAsync(
            new Query<Book, bool>(
                book => book.Id <= 2,
                book => ((bool?)(book.Id == 2))!.Value,
                [new QueryOrder<Book, int>(book => book.Id)]),
            cancellationToken);
        var matched = await provider.ToArrayAsync(
            new Query<Book, int>(book => ((bool?)(book.Id == 2))!.Value, book => book.Id),
            cancellationToken);
        return new NullableBooleanValueResponse(projected, matched);
    }

    public sealed record NullableBooleanValueResponse(bool[] Projected, int[] Matched);

    public async Task<EmptyProjectionResponse> RunSqlEmptyProjectionAsync(
        IProvider<Book> provider,
        CancellationToken cancellationToken)
    {
        var query = new Query<Book, EmptyProjection>(
            book => book.Id <= 2,
            book => new EmptyProjection { },
            [new QueryOrder<Book, int>(book => book.Id)]);
        var distinct = await provider.DistinctAsync(query, cancellationToken);
        var rows = await provider.ToArrayAsync(query, cancellationToken);
        return new EmptyProjectionResponse(rows.Length, distinct.Length);
    }

    private sealed class EmptyProjection;

    public sealed record EmptyProjectionResponse(int Rows, int Distinct);

    public ValueTask<double[]> RunSqlDistinctWidenedProjectionAsync(
        IProvider<Book> provider,
        CancellationToken cancellationToken) =>
        provider.DistinctAsync(
            new Query<Book, double>(
                book => book.Id <= 2,
                book => (double)(book.Id + 9_007_199_254_740_991L)),
            cancellationToken);

    public async Task<int[]> RunSqlDoubleToIntAsync(
        IProvider<Book> provider,
        CancellationToken cancellationToken)
    {
        var matches = await provider.ToArrayAsync(
            new Query<Book, int>(
                book => (int)(book.Pages / 2.0) == 193 && (int)(book.Pages / -2.0) == -193,
                book => book.Id),
            cancellationToken);
        var projected = await provider.ToArrayAsync(
            new Query<Book, int>(book => book.Id == 4, book => (int)(book.Pages / -2.0)),
            cancellationToken);
        return [.. matches, .. projected];
    }

    public ValueTask<int[]> RunSqlServerComputedBooleanNullCheckAsync(
        IProvider<Book> provider,
        CancellationToken cancellationToken) =>
        provider.ToArrayAsync(
            new Query<Book, int>(
                book => ((book.Year > 1900) &
                         (book.Subtitle == null ? (bool?)null : true)) == null,
                book => book.Id,
                [new QueryOrder<Book, int>(book => book.Id)]),
            cancellationToken);

    public ValueTask<int[]> RunSqlDecimalToIntAsync(
        IProvider<Book> provider,
        bool projection,
        CancellationToken cancellationToken) =>
        projection
            ? provider.ToArrayAsync(
                new Query<Book, int>(book => book.Id == 2, book => (int)book.Price),
                cancellationToken)
            : provider.ToArrayAsync(
                new Query<Book, int>(
                    book => (int)book.Price == 9 && (int)(0m - book.Price) == -9,
                    book => book.Id),
                cancellationToken);

    public ValueTask<string?[]> RunPostgreSqlStringConcatenationAsync(
        IProvider<Book> provider,
        CancellationToken cancellationToken) =>
        provider.ToArrayAsync(
            new Query<Book, string?>(
                book => book.Id <= 2,
                book => book.Title + book.Subtitle,
                [new QueryOrder<Book, int>(book => book.Id)]),
            cancellationToken);

    public ValueTask<int[]> RunSqlServerBooleanContainsAsync(
        IProvider<Book> provider,
        CancellationToken cancellationToken)
    {
        var flags = new List<bool> { true };
        return provider.ToArrayAsync(
            new Query<Book, int>(
                book => flags.Contains(book.Id == 2) && Enumerable.Contains(flags, book.Year < 1950),
                book => book.Id),
            cancellationToken);
    }

    public async Task<ConstructedContainsResponse> RunConstructedContainsRegressionAsync(
        IProvider<Book> provider,
        CancellationToken cancellationToken)
    {
        var emptyCount = await provider.CountAsync(
            new Query<Book>(book => Enumerable.Contains(new List<int>(8), book.Id)),
            cancellationToken);
        var populatedCount = await provider.CountAsync(
            new Query<Book>(book =>
                Enumerable.Contains(new List<int>(8) { 1, 3 }, book.Id)),
            cancellationToken);

        return new ConstructedContainsResponse(emptyCount, populatedCount);
    }

    /// <summary>Row counts matched by the empty and populated collection predicates.</summary>
    public sealed record ConstructedContainsResponse(long EmptyCount, long PopulatedCount);

    public async Task<WidenedArithmeticResponse> RunWidenedArithmeticAsync(
        IProvider<Book> provider,
        CancellationToken cancellationToken)
    {
        var results = await provider.ToArrayAsync(
            new Query<Book, WidenedArithmeticResponse>(
                book => book.Id == 2,
                book => new WidenedArithmeticResponse(
                    (double)book.Year / book.Id,
                    (decimal)book.Year / book.Id,
                    (long)book.Year * (book.Year * 2_000),
                    (double)book.Pages / (book.Pages - 1),
                    (decimal)book.Pages / (book.Pages - 1))),
            cancellationToken);
        return results.Single();
    }

    /// <summary>Results of fractional division and multiplication after widening a column.</summary>
    public sealed record WidenedArithmeticResponse(
        double Fraction, decimal DecimalFraction, long Product, double LongFraction, decimal LongDecimalFraction);

    public ValueTask<int[]> RunSqlServerPrefixAsync(
        IProvider<Book> provider,
        CancellationToken cancellationToken) =>
        provider.ToArrayAsync(
            new Query<Book, int>(
                book => book.Title.StartsWith("") &&
                        (book.Title.StartsWith("1984 ") || book.Title.StartsWith("animal ")),
                book => book.Id),
            cancellationToken);

    public ValueTask<int[]> RunSqlServerSuffixAsync(
        IProvider<Book> provider,
        CancellationToken cancellationToken) =>
        provider.ToArrayAsync(
            new Query<Book, int>(
                book => book.Title.EndsWith("") &&
                        (book.Title.EndsWith("1984 ") || book.Title.EndsWith(" farm")),
                book => book.Id),
            cancellationToken);

    public ValueTask<int[]> RunSqlServerEmptySubstringAsync(
        IProvider<Book> provider,
        CancellationToken cancellationToken) =>
        provider.ToArrayAsync(
            new Query<Book, int>(
                book => book.Subtitle!.Contains(""),
                book => book.Id,
                [new QueryOrder<Book, int>(book => book.Id)]),
            cancellationToken);

    public ValueTask<int[]> RunNegatedLiftedComparisonAsync(
        IProvider<Book> provider,
        CancellationToken cancellationToken) =>
        provider.ToArrayAsync(
            new Query<Book, int>(
                book => !((book.Subtitle == null ? (int?)null : book.Year) >= 1950),
                book => book.Id,
                [new QueryOrder<Book, int>(book => book.Id)]),
            cancellationToken);

    public ValueTask<int[]> RunSqlServerCapturedStringPredicateAsync(
        IProvider<Book> provider,
        CancellationToken cancellationToken)
    {
        var empty = string.Empty;
        var matchingIds = new List<int> { 2, 4 };
        var expectedId = 2;
        return provider.ToArrayAsync(
            new Query<Book, int>(
                book => string.IsNullOrEmpty(empty) &&
                        matchingIds.Contains(expectedId) &&
                        int.IsEvenInteger(expectedId) &&
                        book.Id <= expectedId,
                book => book.Id,
                [new QueryOrder<Book, int>(book => book.Id)]),
            cancellationToken);
    }

    public ValueTask<int> RunSqlBitwiseProjectionAsync(
        IProvider<Book> provider,
        CancellationToken cancellationToken) =>
        provider.SingleAsync(
            new Query<Book, int>(book => book.Id == 2, book => ~(book.Year & 7) | book.Id),
            cancellationToken);

    public ValueTask<SingleProjectionResponse> RunSingleProjectionAsync(
        IProvider<Book> provider,
        CancellationToken cancellationToken) =>
        provider.SingleAsync(
            new Query<Book, SingleProjectionResponse>(
                book => book.Id == 1,
                book => new SingleProjectionResponse(
                    book.Year + 1,
                    book.Year,
                    book.Year,
                    ((bool?)(book.Year > 1900)).HasValue)),
            cancellationToken);

    /// <summary>Computed fields and two fields selected from the same column.</summary>
    public sealed record SingleProjectionResponse(int Computed, int Original, int Repeated, bool HasYearComparison);

    public async Task<object> RunNullableSqlExpressionRegressionAsync(
        IProvider<Book> provider,
        bool testCaseInsensitivePrefix,
        CancellationToken cancellationToken)
    {
        var nullableMatches = await provider.ToArrayAsync(
            new Query<Book, int>(
                book => ((int?)book.Year).HasValue,
                book => book.Id,
                [new QueryOrder<Book, int>(book => book.Id)]),
            cancellationToken);
        string? expected = null;
        var nullProjection = await provider.ToArrayAsync(
            new Query<Book, string?>(book => book.Id == 1, _ => expected),
            cancellationToken);

        Ensure(
            nullableMatches.SequenceEqual([1, 2, 3, 4, 5, 6]),
            "Nullable.HasValue did not produce the expected rows.");
        Ensure(
            nullProjection is [null],
            "A captured null projection was not materialized.");
        var projectedFlags = await provider.ToArrayAsync(
            new Query<Book, bool>(
                book => book.Id <= 2,
                book => book.Subtitle != null && book.Year < 1950,
                [new QueryOrder<Book, int>(book => book.Id)]),
            cancellationToken);
        var prefixMatches = testCaseInsensitivePrefix
            ? await provider.ToArrayAsync(
                new Query<Book, int>(
                    book => book.Subtitle!.StartsWith("a fairy"),
                    book => book.Id),
                cancellationToken)
            : null;
        const string subtitle = "a fairy story";
        var nativeMatches = await provider.ToArrayAsync(
            new Query<Book, int>(book => book.Subtitle == subtitle, book => book.Id),
            cancellationToken);
        var inheritedMatches = await provider.ToArrayAsync(
            new SubtitleProjection(subtitle), cancellationToken);
        var inheritedCount = await provider.CountAsync(new SubtitleQuery(subtitle), cancellationToken);
        return new
        {
            ProjectedFlags = projectedFlags,
            PrefixMatches = prefixMatches,
            NativeMatches = nativeMatches,
            InheritedMatches = inheritedMatches,
            InheritedCount = inheritedCount,
            Status = "Nullable SQL expression regression passed."
        };
    }

    private sealed class SubtitleProjection(string value)
        : Query<Book, int>(book => book.Subtitle == value, book => book.Id);

    private sealed class SubtitleQuery(string value)
        : Query<Book>(book => book.Subtitle == value);

    public async Task<object> RunLargeSqlContainsRegressionAsync(
        IProvider<Book> provider,
        CancellationToken cancellationToken)
    {
        var ids = Enumerable.Range(1, 2101).ToArray();
        var largeContains = await provider.CountAsync(
            new Query<Book>(book => ids.Contains(book.Id)),
            cancellationToken);
        var lowerIds = Enumerable.Range(1, 1500).ToArray();
        var upperIds = Enumerable.Range(1501, 1500).ToArray();
        var multipleContains = await provider.CountAsync(
            new Query<Book>(book =>
                lowerIds.Contains(book.Id) || upperIds.Contains(book.Id)),
            cancellationToken);
        Ensure(
            largeContains == 6 && multipleContains == 6,
            "A large SQL Server IN collection returned unexpected rows.");

        return new { Status = "Large SQL Contains regression passed." };
    }

    public async Task<object> RunDistinctOrderingAsync(
        IProvider<Book> provider,
        CancellationToken cancellationToken)
    {
        var genres = await provider.DistinctAsync(
            new Query<Book, string>(
                null,
                book => book.Genre,
                [new QueryOrder<Book, int>(book => book.Year, descending: true)]),
            cancellationToken);

        Ensure(
            genres.SequenceEqual(["Science Fiction", "Fantasy", "Dystopian", "Satire", "Gothic"]),
            "Distinct projection did not preserve source ordering.");

        return new { Genres = genres, Status = "Distinct ordering passed." };
    }

    public async Task<object> RunDistinctPaginationAsync(
        IProvider<Book> provider,
        CancellationToken cancellationToken)
    {
        var genres = await provider.DistinctAsync(
            new Query<Book, string>(
                null,
                book => book.Genre,
                [new QueryOrder<Book, int>(book => book.Year, descending: true)],
                limit: 2),
            cancellationToken);

        Ensure(
            genres.SequenceEqual(["Science Fiction", "Fantasy"]),
            "Pagination was applied before distinct projected values.");

        return new { Genres = genres, Status = "Distinct pagination passed." };
    }

    public async Task<object> RunNullSemanticsAsync(
        IProvider<Book> provider,
        CancellationToken cancellationToken)
    {
        string? expected = null;
        string?[] matchingValues = [null, "A Fairy Story"];
        string?[] nonNullValues = ["A Fairy Story"];
        var contains = await provider.ToArrayAsync(
            new Query<Book, int>(
                book => matchingValues.Contains(book.Subtitle),
                book => book.Id,
                [new QueryOrder<Book, int>(book => book.Id)]),
            cancellationToken);
        var equals = await provider.ToArrayAsync(
            new Query<Book, int>(
                book => string.Equals(book.Subtitle, expected),
                book => book.Id,
                [new QueryOrder<Book, int>(book => book.Id)]),
            cancellationToken);
        var equalsSameColumn = await provider.ToArrayAsync(
            new Query<Book, int>(
                book => string.Equals(book.Subtitle, book.Subtitle),
                book => book.Id,
                [new QueryOrder<Book, int>(book => book.Id)]),
            cancellationToken);
        var notEqualsTitle = await provider.ToArrayAsync(
            new Query<Book, int>(
                book => !string.Equals(book.Subtitle, book.Title),
                book => book.Id,
                [new QueryOrder<Book, int>(book => book.Id)]),
            cancellationToken);
        var notContains = await provider.ToArrayAsync(
            new Query<Book, int>(
                book => !nonNullValues.Contains(book.Subtitle),
                book => book.Id,
                [new QueryOrder<Book, int>(book => book.Id)]),
            cancellationToken);
        var notContainsWithNull = await provider.ToArrayAsync(
            new Query<Book, int>(
                book => !matchingValues.Contains(book.Subtitle),
                book => book.Id,
                [new QueryOrder<Book, int>(book => book.Id)]),
            cancellationToken);

        Ensure(
            contains.SequenceEqual([1, 2, 3, 5, 6]),
            "Collection Contains did not preserve null values.");
        Ensure(
            equals.SequenceEqual([1, 3, 5, 6]),
            "String Equals did not preserve null values.");
        Ensure(
            equalsSameColumn.SequenceEqual([1, 2, 3, 4, 5, 6]),
            "Column-to-column String Equals did not preserve null values.");
        Ensure(
            notEqualsTitle.SequenceEqual([1, 2, 3, 4, 5, 6]),
            "Negated String Equals did not preserve one-sided null values.");

        return new
        {
            Contains = contains,
            Equals = equals,
            EqualsSameColumn = equalsSameColumn,
            NotEqualsTitle = notEqualsTitle,
            NotContains = notContains,
            NotContainsWithNull = notContainsWithNull,
            Status = "Null semantics passed."
        };
    }

    public async Task<object> RunAsync(
        IProvider<Book> provider,
        CancellationToken cancellationToken)
    {
        var transformed = await provider.ToArrayAsync(
            new Query<Book, BookSummary>(
                book => book.Year >= 1900 && book.Pages > 100,
                book => new BookSummary(book.Title, book.Pages, book.Year),
                [
                    new QueryOrder<Book, long>(book => book.Pages, descending: true),
                    new QueryOrder<Book, string>(book => book.Title)
                ],
                limit: 3,
                offset: 1),
            cancellationToken);
        var titlesWithA = await provider.DistinctAsync(
            new Query<Book, string>(book => book.Title.StartsWith("A"), book => book.Title),
            cancellationToken);
        var titleContains = await provider.ToArrayAsync(
            new Query<Book, string>(
                book => book.Title.Contains("and"),
                book => book.Title),
            cancellationToken);
        var yearSet = new[] { 1818, 1949, 1965 };
        var contains = await provider.ToArrayAsync(
            new Query<Book, string>(
                book => yearSet.Contains(book.Year),
                book => book.Title),
            cancellationToken);
        var distinctGenres = await provider.DistinctAsync(
            new Query<Book, string>(null, book => book.Genre),
            cancellationToken);
        var longTitles = await provider.ToArrayAsync(
            new Query<Book, string>(
                book => book.Title.Length > 10,
                book => book.Title),
            cancellationToken);
        var positiveCount = await provider.CountAsync(
            book => book.Price > 0,
            cancellationToken);
        var longCount = await provider.CountAsync(cancellationToken);
        var minimumYear = await provider.MinAsync(
            book => (long)book.Year,
            cancellationToken);
        var maximumYear = await provider.MaxAsync(
            book => (long)book.Year,
            cancellationToken);
        var minimumPages = await provider.MinAsync(
            book => book.Pages,
            cancellationToken);
        var maximumPages = await provider.MaxAsync(
            book => book.Pages,
            cancellationToken);
        var first = await provider.FirstAsync(
            book => book.Id > 0,
            [new QueryOrder<Book, int>(book => book.Id)],
            1,
            0,
            cancellationToken);
        var single = await provider.SingleAsync(
            book => book.Year == 1949,
            cancellationToken);
        var any = await provider.AnyAsync(
            book => book.Genre == "Dystopian",
            cancellationToken);

        Ensure(
            transformed.SequenceEqual(
            [
                new BookSummary("1984", 328, 1949),
                new BookSummary("The Left Hand of Darkness", 304, 1969),
                new BookSummary("A Wizard of Earthsea", 205, 1968)
            ]),
            "Projection, ordering, or pagination returned unexpected results.");
        Ensure(
            titlesWithA.Order().SequenceEqual(["A Wizard of Earthsea", "Animal Farm"]),
            "StartsWith produced unexpected titles.");
        Ensure(
            titleContains.Order().SequenceEqual(["The Left Hand of Darkness"]),
            "Contains produced unexpected titles.");
        Ensure(
            contains.Order().SequenceEqual(["1984", "Frankenstein"]),
            "Collection Contains produced unexpected titles.");
        Ensure(
            distinctGenres.Order().SequenceEqual(
                ["Dystopian", "Fantasy", "Gothic", "Satire", "Science Fiction"]),
            "Distinct genres were unexpected.");
        Ensure(
            longTitles.Order().SequenceEqual(
            [
                "A Wizard of Earthsea",
                "Animal Farm",
                "Frankenstein",
                "The Dispossessed",
                "The Left Hand of Darkness"
            ]),
            "String Length produced unexpected titles.");
        Ensure(
            positiveCount == 6 &&
            longCount == 6 &&
            minimumYear == 1818 &&
            maximumYear == 1974 &&
            minimumPages == 112 &&
            maximumPages == 387,
            "Count or aggregate operations returned unexpected values.");
        Ensure(
            first.Title == "1984" &&
            single.Title == "1984" &&
            any,
            "First, Single, or Any returned an unexpected result.");

        return new
        {
            Transformed = transformed,
            Distinct = titlesWithA,
            StringContains = titleContains,
            Contains = contains,
            DistinctGenres = distinctGenres,
            LongTitles = longTitles,
            PositiveCount = positiveCount,
            LongCount = longCount,
            MinimumYear = minimumYear,
            MaximumYear = maximumYear,
            MinimumPages = minimumPages,
            MaximumPages = maximumPages,
            First = first.Title,
            Single = single.Title,
            Any = any,
            Status = "All LINQ operations passed."
        };
    }

    private static void Ensure(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }

    public sealed record BookSummary(string Title, long Pages, int Year);
}
