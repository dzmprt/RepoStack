using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Linq.Expressions;
using Microsoft.Extensions.DependencyInjection;

namespace RepoStack.SqlServer.Tests;

public sealed class SqlServerExpressionTranslatorTests
{
    [Fact]
    public void ExplicitKeyTakesPrecedenceOverAnIdProperty()
    {
        var metadata = new SqlServerMetadata<ExplicitKeyItem>(new SqlServerOptions());

        Assert.Equal(nameof(ExplicitKeyItem.Code), Assert.Single(metadata.KeyProperties).Property.Name);
    }

    private sealed class ExplicitKeyItem
    {
        public int Id { get; set; }
        [Key]
        public int Code { get; set; }
    }

    [Fact]
    public void OrderedDistinctSupportsAnEmptyObjectInitializer()
    {
        var metadata = new SqlServerMetadata<Item>(new SqlServerOptions());
        var query = new Query<Item, EmptyProjection>(null, item => new EmptyProjection { },
            [new QueryOrder<Item, int>(item => item.Id)]);
        var projection = SqlServerProjection<Item, EmptyProjection>.Create(query.Selector, metadata);
        var command = new SqlServerQueryBuilder<Item>(metadata).BuildDistinct(projection, query);

        Assert.Contains("PARTITION BY [projected_0]", command.Sql);
    }

    private sealed class EmptyProjection;

    [Fact]
    public void NullableBooleanValuePreservesTheSqlKindOfItsOperand()
    {
        var metadata = new SqlServerMetadata<Item>(new SqlServerOptions());
        Expression<Func<Item, bool>> predicate =
            item => ((bool?)(item.Score > 10))!.Value;
        var translator = new SqlServerExpressionTranslator<Item>(predicate, metadata);
        var projection = SqlServerProjection<Item, bool>.Create(predicate, metadata);

        Assert.Equal("([Score] > @p0)", translator.TranslatePredicate(predicate.Body));
        Assert.Equal("CAST(CASE WHEN ([Score] > @s0_0) THEN 1 ELSE 0 END AS bit)", projection.Sql);
    }

    [Fact]
    public void DistinctProjectionUsesTheWidenedTypeBeforeDeduplication()
    {
        var metadata = new SqlServerMetadata<DecimalItem>(new SqlServerOptions());
        var query = new Query<DecimalItem, double>(null, item => (double)(item.Id + 9_007_199_254_740_991L));
        var projection = SqlServerProjection<DecimalItem, double>.Create(query.Selector, metadata);
        var command = new SqlServerQueryBuilder<DecimalItem>(metadata).BuildDistinct(projection, query);

        Assert.Contains("CAST((CAST([Id] AS bigint) + @s0_0) AS float)", command.Sql);
    }

    [Fact]
    public void DoubleToIntConversionTruncatesInPredicatesAndProjections()
    {
        var metadata = new SqlServerMetadata<DecimalItem>(new SqlServerOptions());
        Expression<Func<DecimalItem, bool>> predicate = item => (int)(item.Id / 2.0) == 1;
        var translator = new SqlServerExpressionTranslator<DecimalItem>(predicate, metadata);
        var projection = SqlServerProjection<DecimalItem, int>.Create(
            item => (int)(item.Id / 2.0), metadata);

        Assert.Contains("CAST((CAST([Id] AS float) / @p0) AS int)", translator.Translate(predicate.Body).Sql);
        Assert.Equal("CAST((CAST([Id] AS float) / @s0_0) AS int)", projection.Sql);
    }

    [Fact]
    public void NullCheckUsesAScalarForComputedBoolean()
    {
        Expression<Func<Item, bool>> predicate =
            item => ((bool?)(item.Score > 10) & (bool?)(item.Id > 0)) != null;
        var translation = new SqlServerExpressionTranslator<Item>(
            predicate, new SqlServerMetadata<Item>(new SqlServerOptions())).Translate(predicate.Body);

        Assert.Contains(" AS bit) IS NOT NULL", translation.Sql);
    }

    [Fact]
    public void DecimalToIntConversionIsNotDroppedFromThePredicate()
    {
        Expression<Func<DecimalItem, bool>> predicate = item => (int)item.Price == 9;
        var translation = new SqlServerExpressionTranslator<DecimalItem>(
            predicate, new SqlServerMetadata<DecimalItem>(new SqlServerOptions())).Translate(predicate.Body);

        Assert.Contains("CAST([Price] AS int)", translation.Sql);
    }

    [Fact]
    public void DecimalToIntConversionIsNotDroppedFromTheProjection()
    {
        var projection = SqlServerProjection<DecimalItem, int>.Create(
            item => (int)item.Price, new SqlServerMetadata<DecimalItem>(new SqlServerOptions()));

        Assert.Equal("CAST([Price] AS int)", projection.Sql);
    }

    [Fact]
    public void DeletePreservesTruncationAndRejectsUnsupportedNarrowing()
    {
        var builder = new SqlServerQueryBuilder<DecimalItem>(new SqlServerMetadata<DecimalItem>(new SqlServerOptions()));
        var command = builder.BuildDelete(new Query<DecimalItem>(x => (long)x.Price != 1L));
        Assert.Contains("AS bigint", command.Sql);
        Assert.Throws<NotSupportedException>(() =>
            builder.BuildDelete(new Query<DecimalItem>(x => (byte)x.Id == 1)));
    }

    [Fact]
    public async Task CustomEvaluationRequiresOptInBeforeDatabaseAccess()
    {
        var provider = new BaseSqlServerProvider<Item>(new SqlServerOptions(), null!);
        await Assert.ThrowsAsync<NotSupportedException>(() =>
            provider.CountAsync(new ReimplementedQuery(), default).AsTask());
    }

    [Fact]
    public void CompositeKeyBreaksPagingTies()
    {
        var builder = new SqlServerQueryBuilder<Composite>(new SqlServerMetadata<Composite>(new SqlServerOptions()));
        var command = builder.BuildDelete(new Query<Composite>(limit: 2));
        Assert.Contains("ORDER BY [Tenant] ASC, [Code] ASC", command.Sql);
    }

    private sealed class Composite
    {
        [Key] public int Tenant { get; set; }
        [Key] public int Code { get; set; }
    }

    private sealed class DecimalItem
    {
        public int Id { get; set; }
        public decimal Price { get; set; }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ContainsUsesAScalarForBooleanPredicates(bool useEnumerable)
    {
        var flags = new List<bool> { true };
        Expression<Func<Item, bool>> predicate = useEnumerable
            ? item => Enumerable.Contains(flags, item.Score > 10)
            : item => flags.Contains(item.Score > 10);
        var translation = new SqlServerExpressionTranslator<Item>(
            predicate, new SqlServerMetadata<Item>(new SqlServerOptions())).Translate(predicate.Body);

        Assert.Contains("CAST(CASE WHEN ([Score] > @p0) THEN 1 ELSE 0 END AS bit) IN", translation.Sql);
        Assert.Equal("[true]", translation.Parameters[1].Value);
    }

    [Fact]
    public void TranslatorWidensInt64BeforeFractionalDivision()
    {
        Expression<Func<LongScore, double>> selector = item => (double)item.Score / (item.Score - 1);
        var projection = SqlServerProjection<LongScore, double>.Create(
            selector, new SqlServerMetadata<LongScore>(new SqlServerOptions()));

        Assert.Contains("CAST([Score] AS float) / CAST(([Score] -", projection.Sql);
    }

    [Fact]
    public void PrefixUsesSubstringSearchInsteadOfPaddedEquality()
    {
        Expression<Func<Item, bool>> predicate = item => item.Name.StartsWith("x ");
        var translation = new SqlServerExpressionTranslator<Item>(
            predicate, new SqlServerMetadata<Item>(new SqlServerOptions())).Translate(predicate.Body);

        Assert.Contains("CHARINDEX(@p0, [Name]) = 1", translation.Sql);
        Assert.Equal("x ", Assert.Single(translation.Parameters).Value);
    }

    [Fact]
    public void SuffixUsesLiteralLikeUnderTheColumnCollation()
    {
        Expression<Func<Item, bool>> predicate = item => item.Name.EndsWith("x!%_[] ");
        var translation = new SqlServerExpressionTranslator<Item>(
            predicate, new SqlServerMetadata<Item>(new SqlServerOptions())).Translate(predicate.Body);

        Assert.Contains("[Name] LIKE", translation.Sql);
        Assert.Contains("ESCAPE N'!'", translation.Sql);
        Assert.DoesNotContain("COLLATE", translation.Sql, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("x!%_[] ", Assert.Single(translation.Parameters).Value);
    }

    [Fact]
    public void ContainsMatchesAnEmptyPatternOnlyForNonNullStrings()
    {
        Expression<Func<Item, bool>> predicate = item => item.Note!.Contains("");
        var translation = new SqlServerExpressionTranslator<Item>(
            predicate, new SqlServerMetadata<Item>(new SqlServerOptions())).Translate(predicate.Body);

        Assert.Contains("CHARINDEX(@p0, [Note]) > 0", translation.Sql);
        Assert.Contains("DATALENGTH(@p0) = 0 AND [Note] IS NOT NULL", translation.Sql);
        Assert.Equal(string.Empty, Assert.Single(translation.Parameters).Value);
    }

    [Fact]
    public void NegatedLiftedComparisonTreatsNullAsNotMatchingTheComparison()
    {
        Expression<Func<Item, bool>> predicate = item => !(item.Revision >= 1);
        var translator = new SqlServerExpressionTranslator<Item>(
            predicate, new SqlServerMetadata<Item>(new SqlServerOptions()));

        Assert.Contains("[Revision] IS NOT NULL", translator.TranslatePredicate(predicate.Body));
    }

    [Fact]
    public void CapturedStringAndCollectionConditionsAreNotComparedToBit()
    {
        var empty = string.Empty;
        var values = new List<int> { 2, 4 };
        var id = 2;
        Expression<Func<Item, bool>> predicate =
            item => string.IsNullOrEmpty(empty) && values.Contains(id) && item.Id <= id;
        var translator = new SqlServerExpressionTranslator<Item>(
            predicate, new SqlServerMetadata<Item>(new SqlServerOptions()));

        Assert.DoesNotContain(") = 1", translator.TranslatePredicate(predicate.Body));
    }

    private sealed class LongScore
    {
        public int Id { get; set; }
        public long Score { get; set; }
    }

    [Fact]
    public void InheritedQueryApplicationIsNativeButReimplementationIsCustom()
    {
        Assert.False(BaseSqlServerProvider<Item>.IsCustomQuery(new InheritedQuery()));
        Assert.False(BaseSqlServerProvider<Item>.IsCustomQuery(new InheritedProjection()));
        Assert.True(BaseSqlServerProvider<Item>.IsCustomQuery(new ReimplementedQuery()));
    }

    private sealed class InheritedQuery() : Query<Item>(item => item.Id > 0);

    private sealed class InheritedProjection() : Query<Item, int>(null, item => item.Id);

    private sealed class ReimplementedQuery : Query<Item>, IQuery<Item>
    {
        IQueryable<Item> IQuery<Item>.ApplyQuery(IQueryable<Item> source) =>
            source.Where(item => item.Id > 0);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NegatedContainsDoesNotUseSqlNullAsAnInListValue(bool includeNull)
    {
        string?[] values = includeNull ? [null, "one"] : ["one"];
        Expression<Func<Item, bool>> predicate = item => !values.Contains(item.Note);

        var translation = new SqlServerExpressionTranslator<Item>(
            predicate, new SqlServerMetadata<Item>(new SqlServerOptions())).Translate(predicate.Body);

        Assert.Equal("[\"one\"]", Assert.Single(translation.Parameters).Value);
        Assert.Contains(includeNull ? "[Note] IS NULL" : "[Note] IS NOT NULL", translation.Sql);
    }

    [Fact]
    public void ProjectionUsesAScalarForBooleanPredicates()
    {
        Expression<Func<Item, bool>> selector = item => item.Note != null && item.Score > 10;

        var projection = SqlServerProjection<Item, bool>.Create(
            selector, new SqlServerMetadata<Item>(new SqlServerOptions()));

        Assert.StartsWith("CAST(CASE WHEN ", projection.Sql);
        Assert.EndsWith(" AS bit)", projection.Sql);
    }

    [Fact]
    public void TranslatorUsesBitwiseOperatorsForIntegerOperands()
    {
        Expression<Func<Item, int>> selector = item => ~(item.Score & 7) | item.Id;
        var metadata = new SqlServerMetadata<Item>(new SqlServerOptions());

        var projection = SqlServerProjection<Item, int>.Create(selector, metadata);

        Assert.Equal("((~([Score] & @s0_0)) | [item_id])", projection.Sql);
        Assert.Equal(7, Assert.Single(projection.Parameters).Value);
    }

    [Table("items", Schema = "catalog")]
    private sealed class Item
    {
        [Column("item_id")]
        public int Id { get; set; }

        public string Name { get; set; } = null!;
        public int Score { get; set; }
        public string? Note { get; set; }
        public int? Revision { get; set; }
    }

    [Table("flags", Schema = "catalog")]
    private sealed class Flag
    {
        public int Id { get; set; }

        public bool IsActive { get; set; }
    }

    [Table("keys", Schema = "catalog")]
    private sealed class KeyOnly
    {
        [System.ComponentModel.DataAnnotations.Schema.DatabaseGenerated(
            System.ComponentModel.DataAnnotations.Schema.DatabaseGeneratedOption.Identity)]
        public int Id { get; set; }
    }

    [Table("generated_items", Schema = "catalog")]
    private sealed class GeneratedItem
    {
        [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
        public int Id { get; set; }

        public string Name { get; set; } = null!;
    }

    [Table("quoted_items", Schema = "catalog")]
    private sealed class QuotedItem
    {
        public int Id { get; set; }

        [Column("SELECT label")]
        public int SelectLabel { get; set; }
    }

    [Fact]
    public void TranslatorProducesParameterizedSqlServer()
    {
        var minimumScore = 10;
        var ids = new[] { 2, 4, 6 };
        Expression<Func<Item, bool>> predicate = item =>
            item.Score >= minimumScore &&
            (item.Name.StartsWith("a") || ids.Contains(item.Id)) &&
            item.Note == null &&
            item.Revision.HasValue;

        var metadata = new SqlServerMetadata<Item>(new SqlServerOptions());
        var translation = new SqlServerExpressionTranslator<Item>(predicate, metadata, "p")
            .Translate(predicate.Body);

        Assert.Contains("[Score] >= @p", translation.Sql);
        Assert.Contains(", [Name]) = 1", translation.Sql);
        Assert.Contains("[item_id] IN (SELECT [value] FROM OPENJSON(@p", translation.Sql);
        Assert.Contains("[Note] IS NULL", translation.Sql);
        Assert.Contains("[Revision] IS NOT NULL", translation.Sql);
        Assert.DoesNotContain(translation.Parameters, parameter => parameter.Value is null);
        Assert.Contains(
            translation.Parameters,
            parameter => parameter.Value is "[2,4,6]");
    }

    [Fact]
    public void TranslatorEvaluatesTheCompleteContainsSource()
    {
        var ids = new[] { 1, 2, 3, 4 };
        Expression<Func<Item, bool>> predicate = item =>
            ids.Where(id => id > 2).Contains(item.Id);
        var metadata = new SqlServerMetadata<Item>(new SqlServerOptions());

        var translation = new SqlServerExpressionTranslator<Item>(predicate, metadata)
            .Translate(predicate.Body);

        Assert.Equal(
            ["[3,4]"],
            translation.Parameters.Select(parameter => parameter.Value));
    }

    [Fact]
    public void TranslatorEvaluatesConstructedEnumerableInsteadOfItsArguments()
    {
        Expression<Func<Item, bool>> predicate =
            item => Enumerable.Contains(new List<int>(8), item.Id);

        var translation = new SqlServerExpressionTranslator<Item>(
            predicate, new SqlServerMetadata<Item>(new SqlServerOptions()))
            .Translate(predicate.Body);

        Assert.Equal("(1 = 0)", translation.Sql);
        Assert.Empty(translation.Parameters);
    }

    [Fact]
    public void TranslatorWidensInt32BeforeArithmetic()
    {
        Expression<Func<Item, double>> fraction = item => (double)item.Score / item.Id;
        Expression<Func<Item, decimal>> decimalFraction = item => (decimal)item.Score / item.Id;
        Expression<Func<Item, long>> large = item => (long)item.Score * item.Id;
        var metadata = new SqlServerMetadata<Item>(new SqlServerOptions());

        Assert.Contains("CAST([Score] AS float) /",
            SqlServerProjection<Item, double>.Create(fraction, metadata).Sql);
        Assert.Contains("CAST([Score] AS decimal(10, 0)) /",
            SqlServerProjection<Item, decimal>.Create(decimalFraction, metadata).Sql);
        Assert.Contains("CAST([Score] AS bigint) *",
            SqlServerProjection<Item, long>.Create(large, metadata).Sql);
    }

    [Fact]
    public void NullableBooleanHasValueUsesAScalarOperand()
    {
        Expression<Func<Item, bool>> predicate = item => ((bool?)(item.Score > 10)).HasValue;
        var translator = new SqlServerExpressionTranslator<Item>(
            predicate, new SqlServerMetadata<Item>(new SqlServerOptions()));

        Assert.Equal("(CAST(CASE WHEN ([Score] > @p0) THEN 1 ELSE 0 END AS bit) IS NOT NULL)",
            translator.TranslatePredicate(predicate.Body));
    }

    [Fact]
    public void SingleRowLimitDoesNotWrapUnnamedOrRepeatedProjectionColumns()
    {
        var metadata = new SqlServerMetadata<Item>(new SqlServerOptions());
        var builder = new SqlServerQueryBuilder<Item>(metadata);
        Expression<Func<Item, Projection>> selector =
            item => new Projection(item.Score + 1, item.Score, item.Score);
        var projection = SqlServerProjection<Item, Projection>.Create(selector, metadata);
        var command = builder.BuildSingle(new Query<Item, Projection>(item => item.Id == 1, selector), projection);

        Assert.StartsWith("SELECT TOP (2) ([Score] + ", command.Sql);
        Assert.DoesNotContain("FROM (SELECT", command.Sql);
    }

    private sealed record Projection(int Computed, int First, int Repeated);

    [Fact]
    public void TranslatorPreservesNullSemanticsForContainsAndEquals()
    {
        string? expected = null;
        string?[] values = [null, "known"];
        Expression<Func<Item, bool>> predicate = item =>
            values.Contains(item.Note) && string.Equals(item.Note, expected);
        var metadata = new SqlServerMetadata<Item>(new SqlServerOptions());

        var translation = new SqlServerExpressionTranslator<Item>(predicate, metadata)
            .Translate(predicate.Body);

        Assert.Contains("[Note] IS NULL", translation.Sql);
        Assert.DoesNotContain(
            translation.Parameters,
            parameter => parameter.Value is null);

        Expression<Func<Item, bool>> columns = item =>
            string.Equals(item.Note, item.Name);
        var columnTranslation = new SqlServerExpressionTranslator<Item>(columns, metadata)
            .Translate(columns.Body);

        Assert.Contains("IS NULL AND", columnTranslation.Sql);

        Expression<Func<Item, bool>> columnsNotEqual = item =>
            item.Note != item.Name;
        var columnNotEqualTranslation =
            new SqlServerExpressionTranslator<Item>(columnsNotEqual, metadata)
                .Translate(columnsNotEqual.Body);

        Assert.Contains("IS NOT NULL AND", columnNotEqualTranslation.Sql);
        Assert.Contains("[Name] IS NOT NULL", columnNotEqualTranslation.Sql);
    }

    [Fact]
    public void NullableHasValueRemainsAValidBooleanPredicate()
    {
        Expression<Func<Item, bool>> predicate = item => item.Revision.HasValue;
        var metadata = new SqlServerMetadata<Item>(new SqlServerOptions());

        var sql = new SqlServerQueryBuilder<Item>(metadata)
            .Build(new Query<Item>(predicate))
            .Sql;

        Assert.Contains("WHERE ([Revision] IS NOT NULL)", sql);
        Assert.DoesNotContain("IS NOT NULL) = 1", sql);
    }

    [Fact]
    public void LargeContainsCollectionUsesBoundedParameters()
    {
        var ids = Enumerable.Range(1, 2101).ToArray();
        Expression<Func<Item, bool>> predicate = item => ids.Contains(item.Id);
        var builder = new SqlServerQueryBuilder<Item>(
            new SqlServerMetadata<Item>(new SqlServerOptions()));

        var command = builder.Build(new Query<Item>(predicate));

        Assert.True(command.Parameters.Count < 2100);
        Assert.Contains("OPENJSON", command.Sql);
    }

    [Fact]
    public void MultipleContainsCollectionsRespectCumulativeParameterBudget()
    {
        var first = Enumerable.Range(1, 1500).ToArray();
        var second = Enumerable.Range(1501, 1500).ToArray();
        Expression<Func<Item, bool>> predicate =
            item => first.Contains(item.Id) || second.Contains(item.Id);
        var builder = new SqlServerQueryBuilder<Item>(
            new SqlServerMetadata<Item>(new SqlServerOptions()));

        var command = builder.Build(new Query<Item>(predicate));

        Assert.Equal(2, command.Parameters.Count);
        Assert.Equal(2, command.Sql.Split("OPENJSON").Length - 1);
    }

    [Fact]
    public void ProjectionRejectsNullForNonNullableValue()
    {
        var exception = Assert.Throws<InvalidOperationException>(
            () => SqlServerProjection<Item, int>.ConvertValue(null, typeof(int)));

        Assert.Contains("non-nullable", exception.Message);
    }

    [Fact]
    public void TranslatorPreservesDotNetWhitespaceSemantics()
    {
        Expression<Func<Item, bool>> predicate =
            item => string.IsNullOrWhiteSpace(item.Name);
        var metadata = new SqlServerMetadata<Item>(new SqlServerOptions());

        var translation = new SqlServerExpressionTranslator<Item>(predicate, metadata)
            .Translate(predicate.Body);

        Assert.Contains("\t", translation.Sql);
        Assert.Contains("\u00A0", translation.Sql);
    }

    [Fact]
    public void TranslatorReliesOnDatabaseStringSettings()
    {
        Expression<Func<Item, bool>> predicate = item =>
            item.Name == "mixed case" &&
            item.Name.Contains("mixed") &&
            item.Name.StartsWith("mixed") &&
            item.Name.EndsWith("case") &&
            string.IsNullOrEmpty(item.Note) == false &&
            item.Name.Trim() == "";
        var metadata = new SqlServerMetadata<Item>(new SqlServerOptions());

        var translation = new SqlServerExpressionTranslator<Item>(predicate, metadata)
            .Translate(predicate.Body);

        Assert.DoesNotContain("COLLATE", translation.Sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("CHARINDEX", translation.Sql);
        Assert.Contains(", [Name]) = 1", translation.Sql);
        Assert.Contains("LIKE", translation.Sql);
        Assert.Contains("[Note] IS NULL OR DATALENGTH([Note]) = 0", translation.Sql);
        Assert.Contains("LTRIM(RTRIM([Name]))", translation.Sql);
    }

    [Fact]
    public void TranslatorConcatenatesNullableStringsWithoutTruncatingTheResult()
    {
        Expression<Func<Item, string>> selector = item => item.Note + item.Name;
        var metadata = new SqlServerMetadata<Item>(new SqlServerOptions());

        var translation = new SqlServerExpressionTranslator<Item>(selector, metadata)
            .Translate(selector.Body);

        Assert.Equal("CONCAT(CAST([Note] AS nvarchar(max)), [Name])", translation.Sql);
    }

    [Fact]
    public void QueryBuilderUsesSqlServerPaging()
    {
        var metadata = new SqlServerMetadata<Item>(new SqlServerOptions());
        var query = new Query<Item, ItemResult>(
            item => item.Score > 1,
            item => new ItemResult(item.Id, item.Name.ToUpper()),
            [new QueryOrder<Item, int>(item => item.Score, descending: true)],
            limit: 20,
            offset: 5);
        var command = new SqlServerQueryBuilder<Item>(metadata).Build(query);

        Assert.Equal(
            "SELECT [item_id], UPPER([Name]) FROM [catalog].[items]" +
            " WHERE ([Score] > @w0) ORDER BY [Score] DESC, [item_id] ASC OFFSET 5 ROWS FETCH NEXT 20 ROWS ONLY",
            command.Sql);
    }

    [Fact]
    public void QueryBuilderAddsDeterministicOrderForPagingWithoutOrdering()
    {
        var command = new SqlServerQueryBuilder<Item>(
                new SqlServerMetadata<Item>(new SqlServerOptions()))
            .Build(new Query<Item>(limit: 10, offset: 3));

        Assert.EndsWith(
            "ORDER BY [item_id] ASC OFFSET 3 ROWS FETCH NEXT 10 ROWS ONLY",
            command.Sql);
    }

    [Fact]
    public void QueryBuilderUsesBooleanPredicatesAndDotNetStringLengthSemantics()
    {
        Expression<Func<Flag, bool>> predicate = item => item.IsActive;
        var builder = new SqlServerQueryBuilder<Flag>(
            new SqlServerMetadata<Flag>(new SqlServerOptions()));

        var command = builder.Build(new Query<Flag>(predicate));

        Assert.Equal(
            "SELECT [Id], [IsActive] FROM [catalog].[flags] WHERE [IsActive] = 1",
            command.Sql);
        Assert.Empty(command.Parameters);

        Expression<Func<Item, bool>> length = item => item.Name.Length == 3;
        var lengthCommand = new SqlServerQueryBuilder<Item>(
                new SqlServerMetadata<Item>(new SqlServerOptions()))
            .Build(new Query<Item>(length));
        Assert.Contains("CAST(DATALENGTH(CONVERT(nvarchar(max), [Name])) / 2 AS int)", lengthCommand.Sql);
    }

    [Fact]
    public void DeleteEntityRechecksTheFilterForTheSelectedKey()
    {
        var builder = new SqlServerQueryBuilder<Item>(
            new SqlServerMetadata<Item>(new SqlServerOptions()));

        var command = builder.BuildDeleteEntity(new Item { Id = 4 }, item => item.Score > 10 || item.Score < 0);

        Assert.Equal(
            "DELETE FROM [catalog].[items] WHERE [item_id] = @d0 AND ((([Score] > @w0) OR ([Score] < @w1)))",
            command.Sql);
        Assert.Equal(new (string, object?)[] { ("d0", 4), ("w0", 10), ("w1", 0) }, command.Parameters);
    }

    [Fact]
    public void DeleteManyUsesKeySubqueryForPaging()
    {
        var metadata = new SqlServerMetadata<Item>(new SqlServerOptions());
        var query = new Query<Item>(
            item => item.Score > 0,
            [new QueryOrder<Item, int>(item => item.Id)],
            limit: 10);
        var command = new SqlServerQueryBuilder<Item>(metadata).BuildDelete(query);

        Assert.Contains(
            "DELETE [delete_target] FROM [catalog].[items] AS [delete_target] INNER JOIN " +
            "(SELECT [item_id] FROM [catalog].[items]",
            command.Sql);
        Assert.Contains(
            "[delete_target].[item_id] = [matched].[item_id]",
            command.Sql);
        Assert.Contains(
            "ORDER BY [item_id] ASC OFFSET 0 ROWS FETCH NEXT 10 ROWS ONLY",
            command.Sql);
    }

    [Fact]
    public void DeleteManyIgnoresOrderingWithoutPaging()
    {
        var builder = new SqlServerQueryBuilder<Item>(
            new SqlServerMetadata<Item>(new SqlServerOptions()));
        Expression<Func<Item, bool>> predicate = item => item.Score > 0;

        var unordered = builder.BuildDelete(new Query<Item>(predicate));
        var ordered = builder.BuildDelete(new Query<Item>(
            predicate, [new QueryOrder<Item, int>(item => item.Id)]));

        Assert.Equal(unordered.Sql, ordered.Sql);
        Assert.Equal(unordered.Parameters.ToArray(), ordered.Parameters.ToArray());
    }

    [Fact]
    public void CountAndExistsOmitOrderingWithoutPaging()
    {
        var builder = new SqlServerQueryBuilder<Item>(
            new SqlServerMetadata<Item>(new SqlServerOptions()));
        var query = new Query<Item>(
            item => item.Score > 0,
            [new QueryOrder<Item, int>(item => item.Id)]);

        Assert.DoesNotContain("ORDER BY", builder.BuildCount(query).Sql);
        Assert.DoesNotContain("ORDER BY", builder.BuildExists(query).Sql);
    }

    [Fact]
    public void QueryBuilderBuildsDistinctAndAggregates()
    {
        var builder = new SqlServerQueryBuilder<Item>(
            new SqlServerMetadata<Item>(new SqlServerOptions()));
        var query = new Query<Item>(item => item.Score > 0, limit: 10, offset: 2);

        var distinct = builder.BuildDistinct(query);
        var minimum = builder.BuildAggregate(query, item => (long)item.Score, "MIN");
        var maximum = builder.BuildAggregate(query, item => item.Name, "MAX");

        Assert.Contains("ROW_NUMBER() OVER", distinct.Sql);
        Assert.Contains("[item_id] AS [ordered_0]", distinct.Sql);
        Assert.Contains("OFFSET 2 ROWS FETCH NEXT 10 ROWS ONLY", distinct.Sql);
        Assert.Contains("SELECT MIN([aggregate_value]) FROM (SELECT ", minimum.Sql);
        Assert.Contains("[Score]", minimum.Sql);
        Assert.Contains("SELECT MAX([aggregate_value]) FROM (SELECT [Name]", maximum.Sql);
    }

    [Fact]
    public void OrderedDistinctDoesNotRewriteQuotedIdentifiers()
    {
        var metadata = new SqlServerMetadata<QuotedItem>(new SqlServerOptions());
        var query = new Query<QuotedItem>(
            orderings: [new QueryOrder<QuotedItem, int>(
                item => item.SelectLabel)]);

        var command = new SqlServerQueryBuilder<QuotedItem>(metadata)
            .BuildDistinct(query);

        Assert.Contains("[SELECT label]", command.Sql);
        Assert.DoesNotContain("[SELECT TOP", command.Sql);
        Assert.StartsWith("SELECT [projected_0], [projected_1] FROM (SELECT", command.Sql);
    }

    [Fact]
    public void QueryBuilderAppliesDistinctAfterOrderedProjection()
    {
        var metadata = new SqlServerMetadata<Item>(new SqlServerOptions());
        var query = new Query<Item, string>(
            item => item.Score > 0,
            item => item.Name,
            [new QueryOrder<Item, int>(item => item.Score)]);

        var command = new SqlServerQueryBuilder<Item>(metadata)
            .BuildDistinct(
                SqlServerProjection<Item, string>.Create(query.Selector, metadata),
                query);

        Assert.Contains("ROW_NUMBER() OVER", command.Sql);
        Assert.Contains("PARTITION BY [projected_0]", command.Sql);
        Assert.Contains("ORDER BY [ordered_0] ASC", command.Sql);
    }

    [Fact]
    public void QueryBuilderAppliesPaginationAfterOrderedDistinct()
    {
        var metadata = new SqlServerMetadata<Item>(new SqlServerOptions());
        var query = new Query<Item, string>(
            null,
            item => item.Name,
            [new QueryOrder<Item, int>(item => item.Score, descending: true)],
            limit: 2);

        var command = new SqlServerQueryBuilder<Item>(metadata)
            .BuildDistinct(
                SqlServerProjection<Item, string>.Create(query.Selector, metadata),
                query);

        var distinctPageIndex = command.Sql.IndexOf(
            "WHERE [row_number] = 1 ORDER BY",
            StringComparison.Ordinal);
        var paginationIndex = command.Sql.IndexOf(
            "OFFSET 0 ROWS FETCH NEXT 2 ROWS ONLY",
            StringComparison.Ordinal);

        Assert.True(distinctPageIndex >= 0);
        Assert.True(paginationIndex > distinctPageIndex);
    }

    [Fact]
    public void QueryBuilderNamesComputedAndRepeatedColumnsInUnorderedDistinct()
    {
        var metadata = new SqlServerMetadata<Item>(new SqlServerOptions());
        var query = new Query<Item, Projection>(null,
            item => new Projection(item.Score + 1, item.Score, item.Score), limit: 1);
        var projection = SqlServerProjection<Item, Projection>.Create(query.Selector, metadata);

        var command = new SqlServerQueryBuilder<Item>(metadata).BuildDistinct(projection, query);

        Assert.Contains("([Score] + @s0_0) AS [projected_0], [Score] AS [projected_1], [Score] AS [projected_2]", command.Sql);
    }

    [Fact]
    public void OrderedEntityDistinctDoesNotExposeMappedColumnNamesToRanking()
    {
        var metadata = new SqlServerMetadata<RankedItem>(new SqlServerOptions());
        var query = new Query<RankedItem>(
            orderings: [new QueryOrder<RankedItem, int>(item => item.Id)]);

        var command = new SqlServerQueryBuilder<RankedItem>(metadata).BuildDistinct(query);

        Assert.Contains("[row_number] AS [projected_1]", command.Sql);
    }

    private sealed class RankedItem
    {
        public int Id { get; set; }

        [Column("row_number")]
        public int Rank { get; set; }
    }

    [Fact]
    public async Task BatchValidationHappensBeforeTransactionStart()
    {
        var options = new SqlServerOptions
        {
            StartTransactionsBeforeAnyModification = true
        };
        var transactions = new RecordingTransactionManager();
        var repository = new BaseSqlServerRepository<Item>(
            options,
            new SqlServerSession("Server=localhost;Database=RepoStack"),
            transactions);

        await Assert.ThrowsAsync<ArgumentException>(() =>
            repository.AddManyAsync([new Item(), null!], CancellationToken.None).AsTask());
        await Assert.ThrowsAsync<ArgumentException>(() =>
            repository.UpdateManyAsync([new Item(), null!], CancellationToken.None).AsTask());
        await Assert.ThrowsAsync<ArgumentException>(() =>
            repository.AddManyAsync([], CancellationToken.None).AsTask());
        await Assert.ThrowsAsync<ArgumentException>(() =>
            repository.UpdateManyAsync([], CancellationToken.None).AsTask());
        await Assert.ThrowsAsync<ArgumentException>(() =>
            repository.UpsertManyAsync([], CancellationToken.None).AsTask());
        Assert.False(transactions.BeginCalled);
    }

    [Fact]
    public void QueryBuilderBuildsAtomicUpsert()
    {
        var command = new SqlServerQueryBuilder<Item>(
                new SqlServerMetadata<Item>(new SqlServerOptions()))
            .BuildUpsert(new Item { Id = 4, Name = "updated", Score = 9 });

        Assert.Contains("MERGE INTO [catalog].[items] WITH (HOLDLOCK)", command.Sql);
        Assert.Contains(
            "ON [target].[item_id] = [source].[item_id]",
            command.Sql);
        Assert.Contains(
            "WHEN MATCHED AND (",
            command.Sql);
        Assert.Contains(
            "THEN UPDATE SET [target].[Name] = [source].[Name], " +
            "[target].[Score] = [source].[Score]",
            command.Sql);
        Assert.Contains(
            "WHEN NOT MATCHED THEN INSERT " +
            "([item_id], [Name], [Score], [Note], [Revision])",
            command.Sql);
        Assert.DoesNotContain("IDENTITY_INSERT", command.Sql);
        Assert.DoesNotContain("OUTPUT INSERTED", command.Sql);
        Assert.Contains(command.Parameters, parameter => Equals(parameter.Value, 4));
        Assert.Contains(command.Parameters, parameter => Equals(parameter.Value, "updated"));
    }

    [Fact]
    public void UpdateAndUpsertDetectExactStringChanges()
    {
        var builder = new SqlServerQueryBuilder<Item>(
            new SqlServerMetadata<Item>(new SqlServerOptions()));
        var item = new Item { Id = 4, Name = "Updated " };

        var update = Assert.IsType<SqlServerCommand>(builder.BuildUpdate(item));
        var upsert = builder.BuildUpsert(item);

        Assert.Contains(
            "DATALENGTH(CONVERT(nvarchar(max), [Name])) <> DATALENGTH(CONVERT(nvarchar(max), @s0)) OR " +
            "CONVERT(varbinary(max), CONVERT(nvarchar(max), [Name])) <> CONVERT(varbinary(max), CONVERT(nvarchar(max), @s0))",
            update.Sql);
        Assert.Contains(
            "DATALENGTH(CONVERT(nvarchar(max), [target].[Name])) <> DATALENGTH(CONVERT(nvarchar(max), [source].[Name])) OR " +
            "CONVERT(varbinary(max), CONVERT(nvarchar(max), [target].[Name])) <> " +
            "CONVERT(varbinary(max), CONVERT(nvarchar(max), [source].[Name]))",
            upsert.Sql);
        Assert.Contains(("s0", item.Name), update.Parameters);
        Assert.Contains(("u1", item.Name), upsert.Parameters);
    }

    [Fact]
    public void QueryBuilderUpsertsEntitiesContainingOnlyAKey()
    {
        var command = new SqlServerQueryBuilder<KeyOnly>(
                new SqlServerMetadata<KeyOnly>(new SqlServerOptions()))
            .BuildUpsert(new KeyOnly { Id = 4 });

        Assert.DoesNotContain("WHEN MATCHED THEN UPDATE SET", command.Sql);
        Assert.Contains("WHEN NOT MATCHED THEN INSERT ([Id])", command.Sql);
        Assert.Contains("VALUES ([source].[Id])", command.Sql);
        Assert.StartsWith("SET IDENTITY_INSERT [catalog].[keys] ON;", command.Sql);
        Assert.Contains(
            "BEGIN CATCH SET IDENTITY_INSERT [catalog].[keys] OFF; THROW; END CATCH",
            command.Sql);
    }

    [Fact]
    public void QueryBuilderInsertsExplicitNumericKeyWithoutIdentityInsert()
    {
        var command = new SqlServerQueryBuilder<Item>(
                new SqlServerMetadata<Item>(new SqlServerOptions()))
            .BuildInsert(new Item { Id = 4, Name = "new", Score = 9 });

        Assert.DoesNotContain("IDENTITY_INSERT", command.Sql);
        Assert.Contains(
            "INSERT INTO [catalog].[items]([item_id], [Name], [Score], [Note], [Revision])",
            command.Sql);
        Assert.DoesNotContain("OUTPUT INSERTED", command.Sql);
    }

    [Fact]
    public void IdentityBehaviorRequiresDatabaseGeneratedAttribute()
    {
        var generated = new SqlServerQueryBuilder<GeneratedItem>(
                new SqlServerMetadata<GeneratedItem>(new SqlServerOptions()))
            .BuildInsert(new GeneratedItem { Name = "generated" });

        Assert.DoesNotContain("IDENTITY_INSERT", generated.Sql);
        Assert.Contains("OUTPUT INSERTED.[Id]", generated.Sql);
        Assert.DoesNotContain("([Id],", generated.Sql);
    }

    [Fact]
    public void CountIgnoresPagination()
    {
        var builder = new SqlServerQueryBuilder<Item>(
            new SqlServerMetadata<Item>(new SqlServerOptions()));
        var command = builder.BuildCount(
            new Query<Item>(
                item => item.Score > 0,
                [new QueryOrder<Item, int>(item => item.Id)],
                limit: 10,
                offset: 5));

        Assert.DoesNotContain("ORDER BY", command.Sql);
        Assert.DoesNotContain("OFFSET", command.Sql);
        Assert.DoesNotContain("FETCH", command.Sql);
    }

    [Fact]
    public void DependencyInjectionRegistersScopedConnectionState()
    {
        var services = new ServiceCollection();

        var result = services.AddRepoStackSqlServer(
            "Server=localhost;Database=RepoStack;Integrated Security=true;TrustServerCertificate=true",
            options => options.StartTransactionsBeforeAnyModification = true);

        Assert.Same(services, result);
        Assert.Contains(services, descriptor =>
            descriptor.ServiceType == typeof(SqlServerSession) &&
            descriptor.Lifetime == ServiceLifetime.Scoped);
        Assert.Contains(services, descriptor =>
            descriptor.ServiceType == typeof(IProvider<>) &&
            descriptor.ImplementationType == typeof(BaseSqlServerProvider<>));
        Assert.Contains(services, descriptor =>
            descriptor.ServiceType == typeof(IRepository<>) &&
            descriptor.ImplementationType == typeof(BaseSqlServerRepository<>));
        Assert.Contains(services, descriptor =>
            descriptor.ServiceType == typeof(ITransactionManager) &&
            descriptor.ImplementationType == typeof(SqlServerTransactionManager) &&
            descriptor.Lifetime == ServiceLifetime.Scoped);
    }

    private sealed record ItemResult(int Id, string Name);

    private sealed class RecordingTransactionManager : ITransactionManager
    {
        public bool BeginCalled { get; private set; }
        public bool IsTransactionStarted => false;

        public ValueTask BeginTransactionIfNotExistsAsync(CancellationToken cancellationToken)
        {
            BeginCalled = true;
            return ValueTask.CompletedTask;
        }

        public ValueTask CommitTransactionIfExistsAsync(CancellationToken cancellationToken) =>
            ValueTask.CompletedTask;

        public ValueTask RollbackTransactionIfExistsAsync() => ValueTask.CompletedTask;
    }

    private sealed class ComputedKey
    {
        [DatabaseGenerated(DatabaseGeneratedOption.Computed)]
        public int Id { get; set; }
        public string Name { get; set; } = "";
    }

    [Fact]
    public void ComputedKeysCanBeMatchedAndReturnedButNeverInserted()
    {
        var builder = new SqlServerQueryBuilder<ComputedKey>(new SqlServerMetadata<ComputedKey>(new SqlServerOptions()));
        var row = new ComputedKey { Id = 7, Name = "name" };
        var insert = builder.BuildInsert(row);
        var upsert = builder.BuildUpsert(row);

        Assert.Equal("name", Assert.Single(insert.Parameters).Value);
        Assert.Contains("OUTPUT INSERTED.[Id]", insert.Sql);
        Assert.Contains("[target].[Id] = [source].[Id]", upsert.Sql);
        Assert.Contains("INSERT ([Name]) VALUES ([source].[Name])", upsert.Sql);
        Assert.Contains("OUTPUT INSERTED.[Id]", upsert.Sql);
    }

    [Fact]
    public void ProjectedCountIgnoresPagingAndExistsRetainsIt()
    {
        var metadata = new SqlServerMetadata<ComputedKey>(new SqlServerOptions());
        var builder = new SqlServerQueryBuilder<ComputedKey>(metadata);
        var query = new Query<ComputedKey, string>(r => r.Id > 0, r => r.Name,
            [new QueryOrder<ComputedKey, string>(r => r.Name)], limit: 2, offset: 1);
        var projection = SqlServerProjection<ComputedKey, string>.Create(query.Selector, metadata);
        var count = builder.BuildCount(projection, query);
        Assert.Contains("COUNT_BIG", count.Sql);
        Assert.DoesNotContain("ORDER BY", count.Sql);
        Assert.Contains("OFFSET", builder.BuildExists(projection, query).Sql);
        Assert.DoesNotContain("ORDER BY", builder.BuildExists(projection,
            new Query<ComputedKey, string>(query.Predicate, query.Selector, query.Orderings)).Sql);
    }
}
