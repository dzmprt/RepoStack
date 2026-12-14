using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Linq.Expressions;

namespace RepoStack.PostgreSQL.Tests;

public sealed class PostgreSqlExpressionTranslatorTests
{
    [Fact]
    public void ExplicitKeyTakesPrecedenceOverAnIdProperty()
    {
        var metadata = new PostgreSqlMetadata<ExplicitKeyItem>(new PostgreSqlOptions());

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
        var metadata = new PostgreSqlMetadata<Item>(new PostgreSqlOptions());
        var query = new Query<Item, EmptyProjection>(null, item => new EmptyProjection { },
            [new QueryOrder<Item, int>(item => item.Id)]);
        var projection = PostgreSqlProjection<Item, EmptyProjection>.Create(query.Selector, metadata);
        var command = new PostgreSqlQueryBuilder<Item>(metadata).BuildDistinct(projection, query);

        Assert.Contains("PARTITION BY \"projected_0\"", command.Sql);
    }

    private sealed class EmptyProjection;

    [Fact]
    public void DistinctProjectionUsesTheWidenedTypeBeforeDeduplication()
    {
        var metadata = new PostgreSqlMetadata<DecimalItem>(new PostgreSqlOptions());
        var query = new Query<DecimalItem, double>(null, item => (double)(item.Id + 9_007_199_254_740_991L));
        var projection = PostgreSqlProjection<DecimalItem, double>.Create(query.Selector, metadata);
        var command = new PostgreSqlQueryBuilder<DecimalItem>(metadata).BuildDistinct(projection, query);

        Assert.Contains("CAST((CAST(\"id\" AS bigint) + @s0_0) AS double precision)", command.Sql);
    }

    [Fact]
    public void DoubleToIntConversionTruncatesInPredicatesAndProjections()
    {
        var metadata = new PostgreSqlMetadata<DecimalItem>(new PostgreSqlOptions());
        Expression<Func<DecimalItem, bool>> predicate = item => (int)(item.Id / 2.0) == 1;
        var translator = new PostgreSqlExpressionTranslator<DecimalItem>(predicate, metadata);
        var projection = PostgreSqlProjection<DecimalItem, int>.Create(
            item => (int)(item.Id / 2.0), metadata);

        Assert.Contains("CAST(TRUNC((CAST(\"id\" AS double precision) / @p0)) AS integer)", translator.Translate(predicate.Body).Sql);
        Assert.Equal("CAST(TRUNC((CAST(\"id\" AS double precision) / @s0_0)) AS integer)", projection.Sql);
    }

    [Fact]
    public void DecimalToIntConversionTruncatesBeforeCasting()
    {
        Expression<Func<DecimalItem, bool>> predicate = item => (int)item.Price == 9;
        var translation = new PostgreSqlExpressionTranslator<DecimalItem>(
            predicate, new PostgreSqlMetadata<DecimalItem>(new PostgreSqlOptions())).Translate(predicate.Body);

        Assert.Contains("CAST(TRUNC(\"price\") AS integer)", translation.Sql);
    }

    [Fact]
    public void DecimalToIntConversionIsNotDroppedFromTheProjection()
    {
        var projection = PostgreSqlProjection<DecimalItem, int>.Create(
            item => (int)item.Price, new PostgreSqlMetadata<DecimalItem>(new PostgreSqlOptions()));

        Assert.Equal("CAST(TRUNC(\"price\") AS integer)", projection.Sql);
    }

    [Fact]
    public void DeletePreservesTruncationAndRejectsUnsupportedNarrowing()
    {
        var builder = new PostgreSqlQueryBuilder<DecimalItem>(new PostgreSqlMetadata<DecimalItem>(new PostgreSqlOptions()));
        var command = builder.BuildDelete(new Query<DecimalItem>(x => (long)x.Price != 1L));
        Assert.Contains("AS bigint", command.Sql);
        Assert.Throws<NotSupportedException>(() =>
            builder.BuildDelete(new Query<DecimalItem>(x => (byte)x.Id == 1)));
    }

    [Fact]
    public async Task CustomEvaluationRequiresOptInBeforeDatabaseAccess()
    {
        var provider = new BasePostgreSQLProvider<Item>(new PostgreSqlOptions(), null!);
        await Assert.ThrowsAsync<NotSupportedException>(() =>
            provider.CountAsync(new ReimplementedQuery(), default).AsTask());
    }

    [Fact]
    public void CompositeKeyBreaksPagingTies()
    {
        var builder = new PostgreSqlQueryBuilder<Composite>(new PostgreSqlMetadata<Composite>(new PostgreSqlOptions()));
        var command = builder.BuildDelete(new Query<Composite>(limit: 2));
        Assert.Contains("ORDER BY \"tenant\" ASC, \"code\" ASC", command.Sql);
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

    [Fact]
    public void TranslatorTreatsNullStringOperandsAsEmpty()
    {
        Expression<Func<Item, string?>> selector = item => item.Name + item.Note;
        var translation = new PostgreSqlExpressionTranslator<Item>(
            selector, new PostgreSqlMetadata<Item>(new PostgreSqlOptions())).Translate(selector.Body);

        Assert.Equal("(COALESCE(CAST(\"name\" AS text), '') || COALESCE(CAST(\"note\" AS text), ''))", translation.Sql);
    }

    [Fact]
    public void SuffixUsesCollationAwarePatternMatchingWithLiteralWildcards()
    {
        Expression<Func<Item, bool>> predicate = item => item.Name.EndsWith("\u00C9!%_");
        var translation = new PostgreSqlExpressionTranslator<Item>(
            predicate, new PostgreSqlMetadata<Item>(new PostgreSqlOptions())).Translate(predicate.Body);

        Assert.Contains("LIKE", translation.Sql);
        Assert.Contains("ESCAPE '!'", translation.Sql);
        Assert.DoesNotContain("COLLATE", translation.Sql, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("\u00C9!%_", Assert.Single(translation.Parameters).Value);
    }

    [Fact]
    public void TranslatorWidensInt64BeforeFractionalDivision()
    {
        Expression<Func<LongScore, double>> selector = item => (double)item.Score / (item.Score - 1);
        var translation = new PostgreSqlExpressionTranslator<LongScore>(
            selector, new PostgreSqlMetadata<LongScore>(new PostgreSqlOptions())).Translate(selector.Body);

        Assert.Contains("CAST(\"score\" AS double precision) / CAST((\"score\" -", translation.Sql);
    }

    [Fact]
    public void NegatedLiftedComparisonTreatsNullAsNotMatchingTheComparison()
    {
        Expression<Func<LongScore, bool>> predicate = item => !(item.Rating >= 1);
        var translation = new PostgreSqlExpressionTranslator<LongScore>(
            predicate, new PostgreSqlMetadata<LongScore>(new PostgreSqlOptions())).Translate(predicate.Body);

        Assert.Contains("COALESCE((\"rating\" >=", translation.Sql);
        Assert.Contains(", FALSE)", translation.Sql);
    }

    private sealed class LongScore
    {
        public int Id { get; set; }
        public long Score { get; set; }
        public int? Rating { get; set; }
    }

    [Fact]
    public void OrderedEntityDistinctDoesNotExposeMappedColumnNamesToRanking()
    {
        var metadata = new PostgreSqlMetadata<RankedItem>(new PostgreSqlOptions());
        var query = new Query<RankedItem>(
            orderings: [new QueryOrder<RankedItem, int>(item => item.Id)]);

        var command = new PostgreSqlQueryBuilder<RankedItem>(metadata).BuildDistinct(query);

        Assert.Contains("\"row_number\" AS \"projected_1\"", command.Sql);
    }

    private sealed class RankedItem
    {
        public int Id { get; set; }

        [Column("row_number")]
        public int Rank { get; set; }
    }

    [Fact]
    public void InheritedQueryApplicationIsNativeButReimplementationIsCustom()
    {
        Assert.False(BasePostgreSQLProvider<Item>.IsCustomQuery(new InheritedQuery()));
        Assert.False(BasePostgreSQLProvider<Item>.IsCustomQuery(new InheritedProjection()));
        Assert.True(BasePostgreSQLProvider<Item>.IsCustomQuery(new ReimplementedQuery()));
    }

    private sealed class InheritedQuery() : Query<Item>(item => item.Id > 0);

    private sealed class InheritedProjection() : Query<Item, int>(null, item => item.Id);

    private sealed class ReimplementedQuery : Query<Item>, IQuery<Item>
    {
        IQueryable<Item> IQuery<Item>.ApplyQuery(IQueryable<Item> source) =>
            source.Where(item => item.Id > 0);
    }

    [Fact]
    public void NegatedContainsWithoutNullIncludesTheNullColumn()
    {
        string?[] values = ["one"];
        Expression<Func<Item, bool>> predicate = item => !values.Contains(item.Note);

        var translation = new PostgreSqlExpressionTranslator<Item>(
            predicate, new PostgreSqlMetadata<Item>(new PostgreSqlOptions())).Translate(predicate.Body);

        Assert.Contains("\"note\" IS NOT NULL", translation.Sql);
        Assert.Equal("one", Assert.Single(translation.Parameters).Value);
    }

    [Fact]
    public void StartsWithUsesACollationAwarePositionAtTheStart()
    {
        Expression<Func<Item, bool>> predicate = item => item.Name.StartsWith("a%_");

        var translation = new PostgreSqlExpressionTranslator<Item>(
            predicate, new PostgreSqlMetadata<Item>(new PostgreSqlOptions())).Translate(predicate.Body);

        Assert.Equal("(POSITION(@p0 IN \"name\") = 1)", translation.Sql);
        Assert.Equal("a%_", Assert.Single(translation.Parameters).Value);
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

    [Fact]
    public void TranslatorProducesParameterizedPostgreSql()
    {
        var minimumScore = 10;
        var ids = new[] { 2, 4, 6 };
        Expression<Func<Item, bool>> predicate = item =>
            item.Score >= minimumScore &&
            (item.Name.StartsWith("a") || ids.Contains(item.Id)) &&
            item.Note == null &&
            item.Revision.HasValue;

        var metadata = new PostgreSqlMetadata<Item>(new PostgreSqlOptions());
        var translation = new PostgreSqlExpressionTranslator<Item>(predicate, metadata, "p")
            .Translate(predicate.Body);

        Assert.Contains("\"score\" >= @p", translation.Sql);
        Assert.Contains(" IN \"name\") = 1)", translation.Sql);
        Assert.Contains("\"item_id\" IN (@p", translation.Sql);
        Assert.Contains("\"note\" IS NULL", translation.Sql);
        Assert.Contains("\"revision\" IS NOT NULL", translation.Sql);
        Assert.Equal(minimumScore, translation.Parameters[0].Value);
        Assert.DoesNotContain(translation.Parameters, parameter =>
            parameter.Value is null);
        Assert.Equal(3, translation.Parameters.Count(value => value.Value is int id && ids.Contains(id)));
    }

    [Fact]
    public void TranslatorEvaluatesTheCompleteContainsSource()
    {
        var ids = new[] { 1, 2, 3, 4 };
        Expression<Func<Item, bool>> predicate = item =>
            ids.Where(id => id > 2).Contains(item.Id);
        var metadata = new PostgreSqlMetadata<Item>(new PostgreSqlOptions());

        var translation = new PostgreSqlExpressionTranslator<Item>(predicate, metadata)
            .Translate(predicate.Body);

        Assert.Equal([3, 4], translation.Parameters.Select(parameter => parameter.Value));
    }

    [Fact]
    public void TranslatorEvaluatesConstructedEnumerableInsteadOfItsArguments()
    {
        Expression<Func<Item, bool>> predicate =
            item => Enumerable.Contains(new List<int>(8), item.Id);

        var translation = new PostgreSqlExpressionTranslator<Item>(
            predicate, new PostgreSqlMetadata<Item>(new PostgreSqlOptions()))
            .Translate(predicate.Body);

        Assert.Equal("FALSE", translation.Sql);
        Assert.Empty(translation.Parameters);
    }

    [Fact]
    public void TranslatorWidensInt32BeforeArithmetic()
    {
        Expression<Func<Item, double>> fraction = item => (double)item.Score / item.Id;
        Expression<Func<Item, decimal>> decimalFraction = item => (decimal)item.Score / item.Id;
        Expression<Func<Item, long>> large = item => (long)item.Score * item.Id;
        var metadata = new PostgreSqlMetadata<Item>(new PostgreSqlOptions());

        Assert.Contains("CAST(\"score\" AS double precision) /",
            PostgreSqlProjection<Item, double>.Create(fraction, metadata).Sql);
        Assert.Contains("CAST(\"score\" AS numeric) /",
            PostgreSqlProjection<Item, decimal>.Create(decimalFraction, metadata).Sql);
        Assert.Contains("CAST(\"score\" AS bigint) *",
            PostgreSqlProjection<Item, long>.Create(large, metadata).Sql);
    }

    [Fact]
    public void TranslatorUsesBitwiseOperatorsForIntegerOperands()
    {
        Expression<Func<Item, int>> selector = item => ~(item.Score & 7) | item.Id;
        var metadata = new PostgreSqlMetadata<Item>(new PostgreSqlOptions());

        var projection = PostgreSqlProjection<Item, int>.Create(selector, metadata);

        Assert.Equal("""((~("score" & @s0_0)) | "item_id")""", projection.Sql);
        Assert.Equal(7, Assert.Single(projection.Parameters).Value);
    }

    [Fact]
    public void TranslatorPreservesNullSemanticsForContainsAndEquals()
    {
        string? expected = null;
        string?[] values = [null, "known"];
        Expression<Func<Item, bool>> predicate = item =>
            values.Contains(item.Note) && string.Equals(item.Note, expected);
        var metadata = new PostgreSqlMetadata<Item>(new PostgreSqlOptions());

        var translation = new PostgreSqlExpressionTranslator<Item>(predicate, metadata)
            .Translate(predicate.Body);

        Assert.Contains("\"note\" IS NULL", translation.Sql);
        Assert.DoesNotContain(
            translation.Parameters,
            parameter => parameter.Value is null);

        Expression<Func<Item, bool>> columns = item =>
            string.Equals(item.Note, item.Name);
        var columnTranslation = new PostgreSqlExpressionTranslator<Item>(columns, metadata)
            .Translate(columns.Body);

        Assert.Contains("IS NOT DISTINCT FROM", columnTranslation.Sql);
    }

    [Fact]
    public void ProjectionRejectsNullForNonNullableValue()
    {
        var exception = Assert.Throws<InvalidOperationException>(
            () => PostgreSqlProjection<Item, int>.ConvertValue(null, typeof(int)));

        Assert.Contains("non-nullable", exception.Message);
    }

    [Fact]
    public void TranslatorHandlesStringMethodsArithmeticAndNullableValue()
    {
        Expression<Func<Item, bool>> predicate = item =>
            item.Name.ToUpper() == "TITLE" &&
            item.Score % 2 == 0 &&
#pragma warning disable CS8629
            item.Revision.Value > 3;
#pragma warning restore CS8629

        var metadata = new PostgreSqlMetadata<Item>(new PostgreSqlOptions());
        var translation = new PostgreSqlExpressionTranslator<Item>(predicate, metadata)
            .Translate(predicate.Body);

        Assert.Contains("UPPER(\"name\")", translation.Sql);
        Assert.Contains("(\"score\" % @", translation.Sql);
        Assert.Contains("\"revision\" > @", translation.Sql);
    }

    [Fact]
    public void TranslatorPreservesDotNetWhitespaceSemantics()
    {
        Expression<Func<Item, bool>> predicate =
            item => string.IsNullOrWhiteSpace(item.Name);
        var metadata = new PostgreSqlMetadata<Item>(new PostgreSqlOptions());

        var translation = new PostgreSqlExpressionTranslator<Item>(predicate, metadata)
            .Translate(predicate.Body);

        Assert.Contains("\t", translation.Sql);
        Assert.Contains("\u00A0", translation.Sql);
    }

    [Fact]
    public void TranslatorHandlesLengthCoalesceAndConditionalExpressions()
    {
        Expression<Func<Item, string>> projection = item =>
            item.Name.Length > 3 ? item.Note ?? "unknown" : "short";
        var metadata = new PostgreSqlMetadata<Item>(new PostgreSqlOptions());
        var translation = new PostgreSqlExpressionTranslator<Item>(projection, metadata)
            .Translate(projection.Body);

        Assert.Contains("CHAR_LENGTH(\"name\") > @p", translation.Sql);
        Assert.Contains("CASE WHEN", translation.Sql);
        Assert.Contains("COALESCE(\"note\", @p", translation.Sql);
    }

    [Fact]
    public void QueryBuilderAppliesProjectionOrderingAndPaging()
    {
        var metadata = new PostgreSqlMetadata<Item>(new PostgreSqlOptions());
        var query = new Query<Item, ItemResult>(
            item => item.Score > 1,
            item => new ItemResult(item.Id, item.Name.ToUpper()),
            [new QueryOrder<Item, int>(item => item.Score, descending: true)],
            limit: 20,
            offset: 5);
        var command = new PostgreSqlQueryBuilder<Item>(metadata).Build(query);

        Assert.Equal(
            "SELECT \"item_id\", UPPER(\"name\") FROM \"catalog\".\"items\"" +
            " WHERE (\"score\" > @w0) ORDER BY \"score\" DESC, \"item_id\" ASC LIMIT 20 OFFSET 5",
            command.Sql);
    }

    [Fact]
    public void QueryBuilderAppliesFirstLimitAfterOrdering()
    {
        var metadata = new PostgreSqlMetadata<Item>(new PostgreSqlOptions());
        var builder = new PostgreSqlQueryBuilder<Item>(metadata);
        var query = new Query<Item, string>(
            item => item.Score > 0,
            item => item.Name,
            [new QueryOrder<Item, int>(
                item => item.Score,
                descending: true)],
            limit: 10,
            offset: 4);
        var command = builder.BuildFirst(
            PostgreSqlProjection<Item, string>.Create(query.Selector, metadata),
            new Query<Item, string>(
                query.Predicate,
                query.Selector,
                query.Orderings));

        Assert.Equal(
            "SELECT \"name\" FROM \"catalog\".\"items\"" +
            " WHERE (\"score\" > @w0) ORDER BY \"score\" DESC, \"item_id\" ASC LIMIT 1",
            command.Sql);
        Assert.DoesNotContain("OFFSET", command.Sql);
        Assert.DoesNotContain("FROM (", command.Sql);
    }

    [Fact]
    public void QueryBuilderRejectsUnmappedMembers()
    {
        Expression<Func<Item, string>> expression = item => item.Name.Length.ToString();
        var metadata = new PostgreSqlMetadata<Item>(new PostgreSqlOptions());
        var translator = new PostgreSqlExpressionTranslator<Item>(expression, metadata);

        Assert.Throws<NotSupportedException>(() => translator.Translate(expression.Body));
    }

    [Fact]
    public void DeleteEntityRechecksTheFilterForTheSelectedKey()
    {
        var builder = new PostgreSqlQueryBuilder<Item>(
            new PostgreSqlMetadata<Item>(new PostgreSqlOptions()));

        var command = builder.BuildDeleteEntity(new Item { Id = 4 }, item => item.Score > 10 || item.Score < 0);

        Assert.Equal(
            "DELETE FROM \"catalog\".\"items\" WHERE \"item_id\" = @d0 AND (((\"score\" > @w0) OR (\"score\" < @w1)))",
            command.Sql);
        Assert.Equal(new (string, object?)[] { ("d0", 4), ("w0", 10), ("w1", 0) }, command.Parameters);
    }

    [Fact]
    public void DeleteManyUsesAKeySubqueryForPaging()
    {
        var metadata = new PostgreSqlMetadata<Item>(new PostgreSqlOptions());
        var query = new Query<Item>(
            item => item.Score > 0,
            [new QueryOrder<Item, int>(item => item.Id)],
            limit: 10);
        var command = new PostgreSqlQueryBuilder<Item>(metadata).BuildDelete(query);

        Assert.Contains(
            "DELETE FROM \"catalog\".\"items\" AS delete_target USING " +
            "(SELECT \"item_id\" FROM \"catalog\".\"items\"",
            command.Sql);
        Assert.Contains(
            "WHERE delete_target.\"item_id\" = matched.\"item_id\"",
            command.Sql);
        Assert.Contains("ORDER BY \"item_id\" ASC LIMIT 10", command.Sql);
    }

    [Fact]
    public void QueryBuilderBuildsDistinctAndAggregates()
    {
        var metadata = new PostgreSqlMetadata<Item>(new PostgreSqlOptions());
        var builder = new PostgreSqlQueryBuilder<Item>(metadata);
        var query = new Query<Item>(item => item.Score > 0, limit: 10, offset: 2);

        var distinct = builder.BuildDistinct(builder.Build(query));
        var minimum = builder.BuildAggregate(query, item => (long)item.Score, "MIN");
        var maximum = builder.BuildAggregate(query, item => item.Name, "MAX");

        Assert.StartsWith("SELECT DISTINCT * FROM (SELECT ", distinct.Sql);
        Assert.Contains("LIMIT 10 OFFSET 2", distinct.Sql);
        Assert.Contains("SELECT MIN(\"aggregate_value\") FROM (SELECT ", minimum.Sql);
        Assert.Contains("\"score\"", minimum.Sql);
        Assert.Contains("SELECT MAX(\"aggregate_value\") FROM (SELECT \"name\"", maximum.Sql);
    }

    [Fact]
    public void QueryBuilderAppliesPaginationAfterOrderedDistinct()
    {
        var metadata = new PostgreSqlMetadata<Item>(new PostgreSqlOptions());
        var query = new Query<Item, string>(
            null,
            item => item.Name,
            [new QueryOrder<Item, int>(item => item.Score, descending: true)],
            limit: 2);

        var command = new PostgreSqlQueryBuilder<Item>(metadata)
            .BuildDistinct(
                PostgreSqlProjection<Item, string>.Create(query.Selector, metadata),
                query);

        var distinctPageIndex = command.Sql.IndexOf(
            "WHERE \"row_number\" = 1 ORDER BY",
            StringComparison.Ordinal);
        var limitIndex = command.Sql.IndexOf("LIMIT 2", StringComparison.Ordinal);

        Assert.True(distinctPageIndex >= 0);
        Assert.True(limitIndex > distinctPageIndex);
    }

    [Fact]
    public void QueryBuilderBuildsAtomicUpsert()
    {
        var command = new PostgreSqlQueryBuilder<Item>(
                new PostgreSqlMetadata<Item>(new PostgreSqlOptions()))
            .BuildUpsert(new Item { Id = 4, Name = "updated", Score = 9 });

        Assert.Contains(
            "INSERT INTO \"catalog\".\"items\" AS target " +
            "(\"item_id\", \"name\", \"score\", \"note\", \"revision\")",
            command.Sql);
        Assert.Contains(
            "ON CONFLICT (\"item_id\") DO UPDATE SET " +
            "\"name\" = EXCLUDED.\"name\", \"score\" = EXCLUDED.\"score\"",
            command.Sql);
        Assert.Equal(4, command.Parameters[0].Value);
        Assert.Equal("updated", command.Parameters[1].Value);
        Assert.Equal(9, command.Parameters[2].Value);
    }

    [Fact]
    public void NumericKeysRequireDatabaseGeneratedAttribute()
    {
        var builder = new PostgreSqlQueryBuilder<Item>(
            new PostgreSqlMetadata<Item>(new PostgreSqlOptions()));
        var metadata = new PostgreSqlMetadata<GeneratedItem>(new PostgreSqlOptions());

        var conventional = builder.BuildUpsert(new Item { Id = 4, Name = "explicit", Score = 1 });
        var generated = new PostgreSqlQueryBuilder<GeneratedItem>(metadata)
            .BuildUpsert(new GeneratedItem { Name = "generated" });

        Assert.Contains("\"item_id\"", conventional.Sql);
        Assert.DoesNotContain(
            "INSERT INTO \"catalog\".\"generated_items\" (\"id\"",
            generated.Sql);
        Assert.Contains("RETURNING \"id\"", generated.Sql);
    }

    [Fact]
    public void QueryBuilderSynchronizesIdentitySequenceForExplicitUpsert()
    {
        var entity = new GeneratedItem { Id = 42, Name = "explicit" };
        var command = new PostgreSqlQueryBuilder<GeneratedItem>(
                new PostgreSqlMetadata<GeneratedItem>(new PostgreSqlOptions()))
            .BuildUpsert(entity);

        Assert.Contains("pg_get_serial_sequence", command.Sql);
        Assert.Contains("pg_sequence_last_value(sequence_name)", command.Sql);
        Assert.Contains(
            "CASE WHEN last_value >= minimum_value THEN last_value ELSE setval(sequence_name, minimum_value, true) END",
            command.Sql);
    }

    [Fact]
    public void IdentitySequenceLookupPreservesQuotedRelationName()
    {
        var metadata = new PostgreSqlMetadata<KeyOnly>(new PostgreSqlOptions());
        var command = new PostgreSqlQueryBuilder<KeyOnly>(metadata)
            .BuildUpsert(new KeyOnly { Id = 42 });

        Assert.Contains(
            "\"catalog\".\"keys\"",
            command.Parameters.Select(parameter => parameter.Value).OfType<string>());
    }

    [Fact]
    public void QueryBuilderUpsertsEntitiesContainingOnlyAKey()
    {
        var command = new PostgreSqlQueryBuilder<KeyOnly>(
                new PostgreSqlMetadata<KeyOnly>(new PostgreSqlOptions()))
            .BuildUpsert(new KeyOnly());

        Assert.Contains("DEFAULT VALUES ON CONFLICT (\"id\") DO NOTHING", command.Sql);
        Assert.DoesNotContain("DO UPDATE", command.Sql);
    }

    [Fact]
    public void CountIgnoresPagination()
    {
        var builder = new PostgreSqlQueryBuilder<Item>(
            new PostgreSqlMetadata<Item>(new PostgreSqlOptions()));
        var command = builder.BuildCount(
            builder.Build(new Query<Item>(item => item.Score > 0)));

        Assert.DoesNotContain("LIMIT", command.Sql);
        Assert.DoesNotContain("OFFSET", command.Sql);
    }

    [Fact]
    public void DependencyInjectionRegistersScopedConnectionState()
    {
        var services = new Microsoft.Extensions.DependencyInjection.ServiceCollection();

        var result = services.AddRepoStackPostgreSQL(
            "Host=localhost;Database=repostack;Username=repostack;Password=repostack",
            options => options.StartTransactionsBeforeAnyModification = true);

        Assert.Same(services, result);
        Assert.Contains(services, descriptor =>
            descriptor.ServiceType == typeof(PostgreSqlSession) &&
            descriptor.Lifetime == Microsoft.Extensions.DependencyInjection.ServiceLifetime.Scoped);
        Assert.Contains(services, descriptor =>
            descriptor.ServiceType == typeof(IProvider<>) &&
            descriptor.ImplementationType == typeof(BasePostgreSQLProvider<>));
        Assert.Contains(services, descriptor =>
            descriptor.ServiceType == typeof(IRepository<>) &&
            descriptor.ImplementationType == typeof(BasePostgreSQLRepository<>));
        Assert.Contains(services, descriptor =>
            descriptor.ServiceType == typeof(ITransactionManager) &&
            descriptor.ImplementationType == typeof(PostgreSQLTransactionManager) &&
            descriptor.Lifetime == Microsoft.Extensions.DependencyInjection.ServiceLifetime.Scoped);
    }

    [Fact]
    public async Task BatchValidationHappensBeforeTransactionStart()
    {
        var options = new PostgreSqlOptions
        {
            StartTransactionsBeforeAnyModification = true
        };
        var transactions = new RecordingTransactionManager();
        var repository = new BasePostgreSQLRepository<Item>(
            options,
            new PostgreSqlSession(null!),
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
}
