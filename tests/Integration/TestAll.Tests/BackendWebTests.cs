using System.Text.Json;

namespace TestAll.Tests;

public sealed class BackendWebTests(ApiFixture api) : IClassFixture<ApiFixture>
{
    [Theory]
    [InlineData("PostgreSQL")]
    [InlineData("SqlServer")]
    public async Task SqlProvidersUpdateOrdinaryIdUsingTheExplicitKey(string backend)
    {
        using var response = await api.Client.PostAsync($"api/{backend}/tests/sql-explicit-key", null);
        var content = await response.Content.ReadAsStringAsync();

        Assert.True(response.IsSuccessStatusCode, $"{backend} returned {(int)response.StatusCode}: {content}");
        Assert.Equal(30, JsonSerializer.Deserialize<int>(content));
    }

    [Theory]
    [InlineData("PostgreSQL")]
    [InlineData("SqlServer")]
    public async Task SqlProvidersSupportAnEmptyObjectInitializer(string backend)
    {
        using var response = await api.Client.GetAsync($"api/{backend}/tests/sql-empty-projection");
        var content = await response.Content.ReadAsStringAsync();

        Assert.True(response.IsSuccessStatusCode, $"{backend} returned {(int)response.StatusCode}: {content}");
        using var body = JsonDocument.Parse(content);
        Assert.Equal(2, body.RootElement.GetProperty("rows").GetInt32());
        Assert.Equal(1, body.RootElement.GetProperty("distinct").GetInt32());
    }

    [Fact]
    public async Task SqlServerReadsComputedNullableBooleanValueInPredicatesAndProjections()
    {
        using var response = await api.Client.GetAsync("api/SqlServer/tests/sqlserver-nullable-boolean-value");
        var content = await response.Content.ReadAsStringAsync();

        Assert.True(response.IsSuccessStatusCode, $"SQL Server returned {(int)response.StatusCode}: {content}");
        using var body = JsonDocument.Parse(content);
        Assert.Equal([false, true], body.RootElement.GetProperty("projected").EnumerateArray().Select(value => value.GetBoolean()));
        Assert.Equal([2], body.RootElement.GetProperty("matched").EnumerateArray().Select(value => value.GetInt32()));
    }

    [Fact]
    public async Task MongoDbDeletesOnlyTheEntitySelectedByTheCustomQuery()
    {
        using var response = await api.Client.PostAsync("api/MongoDB/tests/mongodb-custom-delete", null);
        response.EnsureSuccessStatusCode();
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(1, body.RootElement.GetProperty("deleted").GetInt32());
        Assert.Equal([947], body.RootElement.GetProperty("remaining").EnumerateArray().Select(id => id.GetInt32()));
    }

    [Fact]
    public async Task SqlServerEmptySubstringMatchesNonNullStrings()
    {
        using var response = await api.Client.GetAsync("api/SqlServer/tests/sqlserver-empty-substring");
        response.EnsureSuccessStatusCode();
        Assert.Equal(new[] { 2, 4 }, JsonSerializer.Deserialize<int[]>(await response.Content.ReadAsStringAsync()));
    }

    [Fact]
    public async Task SqlServerTreatsSuffixLiterallyUnderSupplementaryCharacterCollation()
    {
        using var response = await api.Client.PostAsync("api/SqlServer/tests/sqlserver-suffix-collation", null);
        response.EnsureSuccessStatusCode();
        Assert.Equal(new[] { 944 }, JsonSerializer.Deserialize<int[]>(await response.Content.ReadAsStringAsync()));
    }

    [Theory]
    [InlineData("PostgreSQL")]
    [InlineData("SqlServer")]
    public async Task SqlDistinctDeduplicatesAfterWidening(string backend)
    {
        using var response = await api.Client.GetAsync($"api/{backend}/tests/sql-distinct-widened-projection");
        var content = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"{backend} returned {(int)response.StatusCode}: {content}");
        Assert.Equal(new[] { 9_007_199_254_740_992d }, JsonSerializer.Deserialize<double[]>(content));
    }

    [Theory]
    [InlineData("PostgreSQL")]
    [InlineData("SqlServer")]
    public async Task SqlDoubleToIntTruncatesTowardZero(string backend)
    {
        using var response = await api.Client.GetAsync($"api/{backend}/tests/sql-double-to-int");
        var content = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"{backend} returned {(int)response.StatusCode}: {content}");
        Assert.Equal(new[] { 4, -193 }, JsonSerializer.Deserialize<int[]>(content));
    }

    [Fact]
    public async Task PostgreSqlConcatenatesStringsAndTreatsNullAsEmpty()
    {
        using var response = await api.Client.GetAsync("api/PostgreSQL/tests/postgresql-string-concatenation");
        var content = await response.Content.ReadAsStringAsync();

        Assert.True(response.IsSuccessStatusCode, $"PostgreSQL returned {(int)response.StatusCode}: {content}");
        Assert.Equal(new[] { "1984", "Animal FarmA Fairy Story" }, JsonSerializer.Deserialize<string[]>(content));
    }

    [Fact]
    public async Task SqlServerContainsAcceptsComputedBooleans()
    {
        using var response = await api.Client.GetAsync("api/SqlServer/tests/sqlserver-boolean-contains");
        var content = await response.Content.ReadAsStringAsync();

        Assert.True(response.IsSuccessStatusCode, $"SQL Server returned {(int)response.StatusCode}: {content}");
        Assert.Equal(new[] { 2 }, JsonSerializer.Deserialize<int[]>(content));
    }

    public static TheoryData<string> Backends => new()
    {
        "EntityFrameworkCore",
        "MongoDB",
        "PostgreSQL",
        "SqlServer"
    };

    [Theory]
    [MemberData(nameof(Backends))]
    public async Task SeededLibraryIsAvailable(string backend)
    {
        using var response = await api.Client.GetAsync($"api/{backend}/books");

        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(
            await response.Content.ReadAsStringAsync());
        Assert.Equal(
            [1, 2, 3, 4, 5, 6],
            document.RootElement
                .EnumerateArray()
                .Select(book => book.GetProperty("id").GetInt32())
                .Order()
                .ToArray());
    }

    [Theory]
    [MemberData(nameof(Backends))]
    public async Task RepoStackRepositoryAndProviderContractPasses(string backend)
    {
        var result = await AssertSuccessfulTestEndpoint($"api/{backend}/tests/repostack", usePost: true);
        Assert.True(result.GetProperty("mutations").GetProperty("replacementPersisted").GetBoolean());
    }

    [Theory]
    [MemberData(nameof(Backends))]
    public async Task RepoStackRepositoryAndProviderContractUsesBackendNeutralStatus(string backend)
    {
        using var response = await api.Client.PostAsync(
            $"api/{backend}/tests/repostack",
            null);
        var content = await response.Content.ReadAsStringAsync();
        Assert.True(
            response.IsSuccessStatusCode,
            $"{backend} returned {(int)response.StatusCode}: {content}");

        using var document = JsonDocument.Parse(content);
        var status = document.RootElement.GetProperty("status").GetString();

        Assert.Equal(
            "All RepoStack provider and repository abstraction methods passed.",
            status);
    }

    [Fact]
    public async Task CancelledEfCoreAddDoesNotLeakIntoLaterOperations()
    {
        await AssertSuccessfulTestEndpoint(
            "api/EntityFrameworkCore/tests/cancelled-add-isolation",
            usePost: true);
    }

    [Fact]
    public async Task EfCoreRegressionContractPasses()
    {
        await AssertSuccessfulTestEndpoint(
            "api/EntityFrameworkCore/tests/ef-regressions",
            usePost: true);
    }

    [Fact]
    public async Task EfCoreBulkDeleteUsesDatabaseMatchesForTrackedEntities()
    {
        var result = await AssertSuccessfulTestEndpoint(
            "api/EntityFrameworkCore/tests/ef-delete-database-matches", usePost: true);
        Assert.Equal(1, result.GetProperty("deleted").GetInt32());
    }

    [Fact]
    public async Task EfCoreRollbackClearsTrackedState()
    {
        await AssertSuccessfulTestEndpoint(
            "api/EntityFrameworkCore/tests/ef-rollback",
            usePost: true);
    }

    [Fact]
    public async Task EfCoreDependencyInjectionPasses()
    {
        await AssertSuccessfulTestEndpoint("api/EntityFrameworkCore/tests/ef-di");
    }

    [Theory]
    [InlineData("MongoDB")]
    [InlineData("PostgreSQL")]
    [InlineData("SqlServer")]
    public async Task EfCoreDependencyInjectionEndpointIsNotExposedForOtherBackends(
        string backend)
    {
        using var response = await api.Client.GetAsync(
            $"api/{backend}/tests/ef-di");

        Assert.Equal(System.Net.HttpStatusCode.NotFound, response.StatusCode);
    }

    [Theory]
    [MemberData(nameof(Backends))]
    public async Task CustomQueryRegressionContractPasses(string backend)
    {
        await AssertSuccessfulTestEndpoint(
            $"api/{backend}/tests/custom-query",
            usePost: true);
    }

    [Theory]
    [MemberData(nameof(Backends))]
    public async Task CustomQueryPaginationRegressionContractPasses(string backend)
    {
        await AssertSuccessfulTestEndpoint(
            $"api/{backend}/tests/custom-query-pagination",
            usePost: true);
    }

    [Theory]
    [MemberData(nameof(Backends))]
    public async Task CancelledPaginationExerciseCleansSeededRows(string backend)
    {
        using var failed = await api.Client.PostAsync(
            $"api/{backend}/tests/custom-query-pagination-cleanup-cancellation",
            null);
        Assert.False(failed.IsSuccessStatusCode);

        await AssertSuccessfulTestEndpoint(
            $"api/{backend}/tests/custom-query-pagination",
            usePost: true);
    }

    [Theory]
    [MemberData(nameof(Backends))]
    public async Task FailedCustomQueryExerciseCleansSeededRows(string backend)
    {
        using var failed = await api.Client.PostAsync(
            $"api/{backend}/tests/custom-query-cleanup-failure",
            null);
        Assert.False(failed.IsSuccessStatusCode);

        await AssertSuccessfulTestEndpoint(
            $"api/{backend}/tests/custom-query",
            usePost: true);
    }

    [Theory]
    [MemberData(nameof(Backends))]
    public async Task CancelledCustomQueryExerciseCleansSeededRows(string backend)
    {
        using var failed = await api.Client.PostAsync(
            $"api/{backend}/tests/custom-query-cleanup-cancellation",
            null);
        Assert.False(failed.IsSuccessStatusCode);

        await AssertSuccessfulTestEndpoint(
            $"api/{backend}/tests/custom-query",
            usePost: true);
    }

    [Theory]
    [InlineData("PostgreSQL")]
    [InlineData("SqlServer")]
    public async Task NullableSqlExpressionRegressionContractPasses(string backend)
    {
        var result = await AssertSuccessfulTestEndpoint($"api/{backend}/tests/nullable-sql-expression");
        Assert.Equal([false, true], result.GetProperty("projectedFlags").EnumerateArray()
            .Select(flag => flag.GetBoolean()));
        if (backend == "PostgreSQL")
        {
            Assert.Equal(2, Assert.Single(result.GetProperty("prefixMatches").EnumerateArray()).GetInt32());
        }
    }

    [Theory]
    [InlineData("PostgreSQL")]
    [InlineData("SqlServer")]
    public async Task InheritedSqlQueriesUseTheDatabaseCollation(string backend)
    {
        var result = await AssertSuccessfulTestEndpoint($"api/{backend}/tests/nullable-sql-expression");
        var nativeMatches = result.GetProperty("nativeMatches").EnumerateArray()
            .Select(match => match.GetInt32()).ToArray();
        Assert.Equal([2], nativeMatches);
        Assert.Equal(nativeMatches, result.GetProperty("inheritedMatches").EnumerateArray()
            .Select(match => match.GetInt32()));
        Assert.Equal(nativeMatches.Length, result.GetProperty("inheritedCount").GetInt64());
    }

    [Fact]
    public async Task PostgreSqlSuffixUsesTheColumnCollationAndMatchesWildcardsLiterally()
    {
        using var response = await api.Client.PostAsync("api/PostgreSQL/tests/postgresql-suffix-collation", null);
        var content = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"PostgreSQL returned {(int)response.StatusCode}: {content}");
        Assert.Equal(944, Assert.Single(Assert.IsType<int[]>(JsonSerializer.Deserialize<int[]>(content))));
    }

    [Fact]
    public async Task SqlServerChecksComputedBooleanForNull()
    {
        using var response = await api.Client.GetAsync("api/SqlServer/tests/sqlserver-computed-boolean-null");
        var content = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"SQL Server returned {(int)response.StatusCode}: {content}");
        Assert.Equal([1, 3, 6], Assert.IsType<int[]>(JsonSerializer.Deserialize<int[]>(content)));
    }

    [Theory]
    [InlineData("PostgreSQL", false, 2)]
    [InlineData("SqlServer", false, 2)]
    [InlineData("PostgreSQL", true, 9)]
    [InlineData("SqlServer", true, 9)]
    public async Task SqlDecimalToIntTruncatesTowardZero(string backend, bool projection, int expected)
    {
        using var response = await api.Client.GetAsync($"api/{backend}/tests/sql-decimal-to-int?projection={projection}");
        var content = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"{backend} returned {(int)response.StatusCode}: {content}");
        Assert.Equal(expected, Assert.Single(Assert.IsType<int[]>(JsonSerializer.Deserialize<int[]>(content))));
    }

    [Fact]
    public async Task LargeSqlContainsRegressionContractPasses()
    {
        await AssertSuccessfulTestEndpoint(
            "api/SqlServer/tests/large-sql-contains");
    }

    [Fact]
    public async Task SqlServerDeletesAllMatchesForAnOrderedQueryWithoutPaging()
    {
        using var response = await api.Client.PostAsync("api/SqlServer/tests/sqlserver-ordered-delete", null);
        var content = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"SQL Server returned {(int)response.StatusCode}: {content}");
        using var document = JsonDocument.Parse(content);
        Assert.Equal(2, document.RootElement.GetInt32());
    }

    [Theory]
    [InlineData("PostgreSQL")]
    [InlineData("SqlServer")]
    public async Task ContainsUsesValuesOfConstructedCollections(string backend)
    {
        using var response = await api.Client.GetAsync($"api/{backend}/tests/constructed-contains");
        var content = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"{backend} returned {(int)response.StatusCode}: {content}");

        using var document = JsonDocument.Parse(content);
        Assert.Equal(0, document.RootElement.GetProperty("emptyCount").GetInt32());
        Assert.Equal(2, document.RootElement.GetProperty("populatedCount").GetInt32());
    }

    [Theory]
    [InlineData("PostgreSQL")]
    [InlineData("SqlServer")]
    public async Task SqlArithmeticUsesWidenedNumericTypes(string backend)
    {
        using var response = await api.Client.GetAsync($"api/{backend}/tests/widened-arithmetic");
        var content = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"{backend} returned {(int)response.StatusCode}: {content}");

        using var document = JsonDocument.Parse(content);
        Assert.Equal(972.5, document.RootElement.GetProperty("fraction").GetDouble());
        Assert.Equal(972.5m, document.RootElement.GetProperty("decimalFraction").GetDecimal());
        Assert.Equal(7_566_050_000L, document.RootElement.GetProperty("product").GetInt64());
        Assert.Equal(112d / 111, document.RootElement.GetProperty("longFraction").GetDouble(), 12);
        Assert.Equal(Math.Round(112m / 111, 6),
            Math.Round(document.RootElement.GetProperty("longDecimalFraction").GetDecimal(), 6));
    }

    [Theory]
    [InlineData("sqlserver-prefix")]
    [InlineData("sqlserver-suffix")]
    public async Task SqlServerAffixSearchDoesNotPadTheSearchedValue(string endpoint)
    {
        using var response = await api.Client.GetAsync($"api/SqlServer/tests/{endpoint}");
        var content = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"SQL Server returned {(int)response.StatusCode}: {content}");
        Assert.Equal(2, Assert.Single(Assert.IsType<int[]>(JsonSerializer.Deserialize<int[]>(content))));
    }

    [Theory]
    [InlineData("PostgreSQL")]
    [InlineData("SqlServer")]
    public async Task SqlNegatedLiftedComparisonIncludesNulls(string backend)
    {
        using var response = await api.Client.GetAsync($"api/{backend}/tests/sql-negated-lifted-comparison");
        var content = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"{backend} returned {(int)response.StatusCode}: {content}");
        Assert.Equal([1, 2, 3, 5, 6], Assert.IsType<int[]>(JsonSerializer.Deserialize<int[]>(content)));
    }

    [Fact]
    public async Task SqlServerAcceptsCapturedStringAndCollectionConditionsInPredicates()
    {
        using var response = await api.Client.GetAsync("api/SqlServer/tests/sqlserver-captured-string-predicate");
        var content = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"SQL Server returned {(int)response.StatusCode}: {content}");
        Assert.Equal([1, 2], Assert.IsType<int[]>(JsonSerializer.Deserialize<int[]>(content)));
    }

    [Theory]
    [InlineData("PostgreSQL")]
    [InlineData("SqlServer")]
    public async Task SqlProjectsIntegralBitwiseExpressions(string backend)
    {
        using var response = await api.Client.GetAsync($"api/{backend}/tests/sql-bitwise-projection");
        var content = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"{backend} returned {(int)response.StatusCode}: {content}");
        using var document = JsonDocument.Parse(content);
        Assert.Equal(~(1945 & 7) | 2, document.RootElement.GetInt32());
    }

    [Fact]
    public async Task SqlServerSingleSupportsComputedAndRepeatedColumns()
    {
        using var response = await api.Client.GetAsync("api/SqlServer/tests/sqlserver-single-projection");
        var content = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"SQL Server returned {(int)response.StatusCode}: {content}");

        using var document = JsonDocument.Parse(content);
        Assert.True(document.RootElement.GetProperty("hasYearComparison").GetBoolean());
        Assert.Equal(1950, document.RootElement.GetProperty("computed").GetInt32());
        Assert.Equal(1949, document.RootElement.GetProperty("original").GetInt32());
        Assert.Equal(1949, document.RootElement.GetProperty("repeated").GetInt32());
    }

    [Theory]
    [InlineData("SqlServer", "sqlserver-quoted-distinct")]
    [InlineData("PostgreSQL", "postgresql-quoted-distinct")]
    public async Task OrderedDistinctUsesAliasesIndependentOfMappedColumns(string backend, string endpoint)
    {
        await AssertSuccessfulTestEndpoint(
            $"api/{backend}/tests/{endpoint}",
            usePost: true);
    }

    [Fact]
    public async Task SqlServerUnorderedDistinctAcceptsComputedAndRepeatedColumns()
    {
        await AssertSuccessfulTestEndpoint(
            "api/SqlServer/tests/sqlserver-quoted-distinct?unordered=true",
            usePost: true);
    }

    [Fact]
    public async Task FailedSqlServerExerciseCleansSeededRows()
    {
        using var failed = await api.Client.PostAsync(
            "api/SqlServer/tests/sqlserver-quoted-distinct-cleanup-failure",
            null);
        Assert.False(failed.IsSuccessStatusCode);

        await AssertSuccessfulTestEndpoint(
            "api/SqlServer/tests/sqlserver-quoted-distinct",
            usePost: true);
    }

    [Fact]
    public async Task CancelledSqlServerExerciseCleansSeededRows()
    {
        using var failed = await api.Client.PostAsync(
            "api/SqlServer/tests/sqlserver-quoted-distinct-cleanup-cancellation",
            null);
        Assert.False(failed.IsSuccessStatusCode);

        await AssertSuccessfulTestEndpoint(
            "api/SqlServer/tests/sqlserver-quoted-distinct",
            usePost: true);
    }

    [Theory]
    [InlineData("PostgreSQL")]
    [InlineData("SqlServer")]
    public async Task DotNetWhitespaceSemanticsPass(string backend)
    {
        await AssertSuccessfulTestEndpoint(
            $"api/{backend}/tests/whitespace",
            usePost: true);
    }

    [Theory]
    [InlineData("PostgreSQL")]
    [InlineData("SqlServer")]
    public async Task CancelledWhitespaceExerciseCleansSeededRows(string backend)
    {
        using var failed = await api.Client.PostAsync(
            $"api/{backend}/tests/whitespace-cleanup-cancellation",
            null);
        Assert.False(failed.IsSuccessStatusCode);

        await AssertSuccessfulTestEndpoint(
            $"api/{backend}/tests/whitespace",
            usePost: true);
    }

    [Fact]
    public async Task MisleadingPassedSubstringIsRejected()
    {
        await Assert.ThrowsAsync<Xunit.Sdk.TrueException>(() =>
            AssertSuccessfulTestEndpoint(
                "api/EntityFrameworkCore/tests/not-passed"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PostgreSqlIdentityRegressionContractPasses(bool quotedTable)
    {
        await AssertSuccessfulTestEndpoint(
            quotedTable ? "api/PostgreSQL/tests/postgresql-identity?quoted=true" :
                "api/PostgreSQL/tests/postgresql-identity",
            usePost: true);
    }

    [Theory]
    [MemberData(nameof(Backends))]
    public async Task LinqOperationsPass(string backend)
    {
        await AssertSuccessfulTestEndpoint($"api/{backend}/tests/linq");
    }

    [Theory]
    [MemberData(nameof(Backends))]
    public async Task NullLinqSemanticsPass(string backend)
    {
        var result = await AssertSuccessfulTestEndpoint($"api/{backend}/tests/null-semantics");
        Assert.Equal([1, 3, 4, 5, 6], result.GetProperty("notContains").EnumerateArray()
            .Select(id => id.GetInt32()));
        Assert.Equal([4], result.GetProperty("notContainsWithNull").EnumerateArray()
            .Select(id => id.GetInt32()));
    }

    [Theory]
    [MemberData(nameof(Backends))]
    public async Task DistinctOrderingPass(string backend)
    {
        await AssertSuccessfulTestEndpoint($"api/{backend}/tests/distinct-ordering");
    }

    [Theory]
    [MemberData(nameof(Backends))]
    public async Task DistinctPaginationPass(string backend)
    {
        await AssertSuccessfulTestEndpoint($"api/{backend}/tests/distinct-pagination");
    }

    [Theory]
    [MemberData(nameof(Backends))]
    public async Task CompleteExercisePasses(string backend)
    {
        await AssertSuccessfulTestEndpoint($"api/{backend}/tests/all", usePost: true);
    }

    private async Task<JsonElement> AssertSuccessfulTestEndpoint(string path, bool usePost = false)
    {
        using var response = usePost
            ? await api.Client.PostAsync(path, null)
            : await api.Client.GetAsync(path);
        var content = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.IsSuccessStatusCode,
            $"{path} returned {(int)response.StatusCode}: {content}");

        using var document = JsonDocument.Parse(content);
        var status = document.RootElement.GetProperty("status").GetString();
        Assert.True(
            !string.IsNullOrWhiteSpace(status) &&
            status.EndsWith("passed.", StringComparison.OrdinalIgnoreCase) &&
            !status.Contains("not passed", StringComparison.OrdinalIgnoreCase),
            $"{path} returned an unsuccessful status: {status}");
        return document.RootElement.Clone();
    }
}
