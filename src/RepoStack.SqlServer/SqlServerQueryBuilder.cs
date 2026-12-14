using System.Linq.Expressions;
using System.Reflection;

namespace RepoStack.SqlServer;

internal sealed class SqlServerQueryBuilder<TEntity> where TEntity : class
{
    private readonly SqlServerMetadata<TEntity> metadata;

    public SqlServerQueryBuilder(SqlServerMetadata<TEntity> metadata)
    {
        this.metadata = metadata;
    }

    public string SelectColumns => metadata.SelectColumns;

    public SqlServerCommand Build<TResult>(
        IQuery<TEntity, TResult> query,
        SqlServerProjection<TEntity, TResult>? projection = null)
    {
        projection ??= SqlServerProjection<TEntity, TResult>.Create(query.Selector, metadata);
        return BuildCore(query.Predicate, query.Orderings, query.Limit, query.Offset, projection.Sql, projection.Parameters);
    }

    public SqlServerCommand Build(IQuery<TEntity> query) =>
        BuildCore(query.Predicate, query.Orderings, query.Limit, query.Offset, SelectColumns, []);

    public SqlServerCommand Build<TResult>(
        SqlServerProjection<TEntity, TResult> projection,
        IQuery<TEntity, TResult> query) =>
        BuildCore(query.Predicate, query.Orderings, query.Limit, query.Offset, projection.Sql, projection.Parameters);

    public SqlServerCommand BuildDelete(IQuery<TEntity> query)
    {
        if (!query.Limit.HasValue && !query.Offset.HasValue)
        {
            var where = TranslatePredicate(query.Predicate, "w");
            return new SqlServerCommand(
                $"DELETE FROM {metadata.QuotedTableName}{where.Sql}",
                where.Parameters);
        }

        var keys = metadata.KeyProperties;
        var matches = BuildCore(
            query.Predicate,
            query.Orderings,
            query.Limit,
            query.Offset,
            string.Join(", ", keys.Select(key => key.QuotedColumnName)),
            []);
        return new SqlServerCommand(
            $"DELETE [delete_target] FROM {metadata.QuotedTableName} AS [delete_target] " +
            $"INNER JOIN ({matches.Sql}) AS [matched] ON " +
            string.Join(" AND ", keys.Select(key =>
                $"[delete_target].{key.QuotedColumnName} = [matched].{key.QuotedColumnName}")),
            matches.Parameters);
    }

    public SqlServerCommand BuildDeleteSelection(Expression<Func<TEntity, bool>>? predicate)
    {
        var where = TranslatePredicate(predicate, "w");
        return new SqlServerCommand(
            $"SELECT TOP (2) {SelectColumns} FROM {metadata.QuotedTableName} WITH (UPDLOCK, HOLDLOCK){where.Sql}",
            where.Parameters);
    }

    public SqlServerCommand BuildDeleteEntity(TEntity entity, Expression<Func<TEntity, bool>>? predicate)
    {
        var keys = metadata.KeyProperties
            .Select((property, index) => (
                property.QuotedColumnName,
                Parameter: (Name: $"d{index}", Value: property.Property.GetValue(entity))))
            .ToArray();
        var filter = TranslatePredicate(predicate, "w", conjunction: true);
        return new SqlServerCommand(
            $"DELETE FROM {metadata.QuotedTableName} WHERE " +
            string.Join(" AND ", keys.Select(key => $"{key.QuotedColumnName} = @{key.Parameter.Name}")) +
            filter.Sql,
            keys.Select(key => key.Parameter).Concat(filter.Parameters).ToArray());
    }

    public SqlServerCommand BuildInsert(TEntity entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        var generatedKeys = metadata.KeyProperties.Where(key => key.IsGenerated).ToArray();
        var properties = metadata.Properties
            .Where(property =>
                !property.IsGenerated ||
                property.IsIdentity && !IsDefaultValue(
                    property.Property.GetValue(entity),
                    property.Property.PropertyType))
            .ToArray();
        var parameters = properties
            .Select((property, index) => (
                Name: $"i{index}",
                Value: property.Property.GetValue(entity)))
            .ToArray();
        var columns = properties.Length == 0
            ? string.Empty
            : $"({string.Join(", ", properties.Select(property => property.QuotedColumnName))})";
        var values = properties.Length == 0
            ? " DEFAULT VALUES"
            : $" VALUES ({string.Join(", ", parameters.Select(parameter => $"@{parameter.Name}"))})";
        var output = generatedKeys.Length == 0
            ? string.Empty
            : $" OUTPUT {string.Join(", ", generatedKeys.Select(key =>
                $"INSERTED.{key.QuotedColumnName}"))}";
        var identityInsert = properties.Any(property => property.IsIdentity);
        var operation = $"INSERT INTO {metadata.QuotedTableName}{columns}{output}{values};";
        var sql = identityInsert
            ? WrapIdentityInsert(operation)
            : operation;

        return new SqlServerCommand(
            sql,
            parameters);
    }

    public SqlServerCommand? BuildUpdate(TEntity entity)
    {
        var assignments = metadata.Properties
            .Where(property => !property.IsKey && !property.IsGenerated)
            .Select((property, index) => (
                Property: property,
                Parameter: (Name: $"s{index}", Value: property.Property.GetValue(entity))))
            .ToArray();
        if (assignments.Length == 0)
        {
            return null;
        }

        var keys = metadata.KeyProperties
            .Select((property, index) => (
                property.QuotedColumnName,
                Parameter: (Name: $"k{index}", Value: property.Property.GetValue(entity))))
            .ToArray();
        var parameters = assignments.Select(item => item.Parameter)
            .Concat(keys.Select(item => item.Parameter))
            .ToArray();
        return new SqlServerCommand(
            $"UPDATE {metadata.QuotedTableName} SET " +
            string.Join(", ", assignments.Select(item =>
                $"{item.Property.QuotedColumnName} = @{item.Parameter.Name}")) +
            " WHERE " +
            string.Join(" AND ", keys.Select(item =>
                $"{item.QuotedColumnName} = @{item.Parameter.Name}")) +
            " AND (" +
            string.Join(" OR ", assignments.Select(item => BuildChangedCondition(
                item.Property, item.Property.QuotedColumnName, $"@{item.Parameter.Name}"))) +
            ")",
            parameters);
    }

    public SqlServerCommand BuildUpdateLock(TEntity entity)
    {
        var keys = metadata.KeyProperties
            .Select((property, index) => (
                property.QuotedColumnName,
                Parameter: (Name: $"k{index}", Value: property.Property.GetValue(entity))))
            .ToArray();
        return new SqlServerCommand(
            $"SELECT 1 FROM {metadata.QuotedTableName} WITH (UPDLOCK, HOLDLOCK) WHERE " +
            string.Join(" AND ", keys.Select(key => $"{key.QuotedColumnName} = @{key.Parameter.Name}")),
            keys.Select(key => key.Parameter).ToArray());
    }

    public SqlServerCommand BuildUpsert(TEntity entity)
    {
        ArgumentNullException.ThrowIfNull(entity);

        var setProperties = metadata.Properties
            .Where(property => !property.IsKey && !property.IsGenerated)
            .ToArray();

        var sourceProperties = metadata.KeyProperties
            .Concat(setProperties)
            .DistinctBy(property => property.ColumnName)
            .ToArray();
        var parameters = sourceProperties
            .Select((property, index) => (
                Name: $"u{index}",
                Value: property.Property.GetValue(entity)))
            .ToArray();
        var insertProperties = metadata.Properties
            .Where(property =>
                !property.IsGenerated ||
                property.IsIdentity && !IsDefaultValue(
                    property.Property.GetValue(entity),
                    property.Property.PropertyType))
            .ToArray();
        var sourceColumns = sourceProperties.Select((property, index) =>
            $"@u{index} AS {property.QuotedColumnName}");
        var keyMatch = string.Join(" AND ", metadata.KeyProperties.Select(
            property =>
                $"[target].{property.QuotedColumnName} = [source].{property.QuotedColumnName}"));
        var changedCondition = string.Join(" OR ", setProperties.Select(property => BuildChangedCondition(
            property, $"[target].{property.QuotedColumnName}", $"[source].{property.QuotedColumnName}")));
        var assignments = setProperties.Length == 0
            ? string.Empty
            : $"WHEN MATCHED AND ({changedCondition}) THEN UPDATE SET {string.Join(", ", setProperties.Select(
                property =>
                    $"[target].{property.QuotedColumnName} = [source].{property.QuotedColumnName}"))} ";
        var insertColumns = string.Join(
            ", ",
            insertProperties.Select(property => property.QuotedColumnName));
        var insertClause = insertProperties.Length == 0
            ? "INSERT DEFAULT VALUES"
            : $"INSERT ({insertColumns}) VALUES ({string.Join(
                ", ",
                insertProperties.Select(property =>
                    $"[source].{property.QuotedColumnName}"))})";
        var output = metadata.KeyProperties.Any(property => property.IsGenerated)
            ? $" OUTPUT {string.Join(", ", metadata.KeyProperties
                .Where(property => property.IsGenerated)
                .Select(property => $"INSERTED.{property.QuotedColumnName}"))}"
            : string.Empty;

        var identityInsert = insertProperties.Any(property => property.IsIdentity);
        var operation =
            $"MERGE INTO {metadata.QuotedTableName} WITH (HOLDLOCK) AS [target] " +
            $"USING (SELECT {string.Join(", ", sourceColumns)}) AS [source] ON {keyMatch} " +
            $"{assignments}WHEN NOT MATCHED THEN {insertClause}{output};";
        var sql = identityInsert
            ? WrapIdentityInsert(operation)
            : operation;

        return new SqlServerCommand(
            sql,
            parameters);
    }

    public SqlServerCommand BuildUnfiltered() =>
        new($"SELECT {SelectColumns} FROM {metadata.QuotedTableName}", []);

    public SqlServerCommand BuildFirst(IQuery<TEntity> query)
        => BuildCore(
            query.Predicate,
            StableOrder(query.Orderings),
            null,
            null,
            $"TOP (1) {SelectColumns}",
            []);

    public SqlServerCommand BuildFirst<TResult>(
        SqlServerProjection<TEntity, TResult> projection,
        IQuery<TEntity, TResult> query)
        => BuildCore(
            query.Predicate,
            StableOrder(query.Orderings),
            null,
            null,
            $"TOP (1) {projection.Sql}",
            projection.Parameters);

    public SqlServerCommand BuildDistinct(IQuery<TEntity> query)
    {
        if (query.Orderings.Count == 0 && !query.Limit.HasValue && !query.Offset.HasValue)
        {
            var source = BuildCore(
                query.Predicate,
                [],
                null,
                null,
                SelectColumns,
                []);
            return BuildDistinct(source);
        }

        var projectedQuery = new Query<TEntity, TEntity>(
            query.Predicate, entity => entity, query.Orderings, query.Limit, query.Offset);
        return BuildDistinct(
            SqlServerProjection<TEntity, TEntity>.Create(projectedQuery.Selector, metadata),
            projectedQuery);
    }

    public SqlServerCommand BuildDistinct<TResult>(
        SqlServerProjection<TEntity, TResult> projection,
        IQuery<TEntity, TResult> query)
    {
        var projectedColumns = projection.Expressions
            .Select((expression, index) => $"{expression} AS [projected_{index}]")
            .ToArray();
        if (query.Orderings.Count == 0 && !query.Limit.HasValue && !query.Offset.HasValue)
        {
            var source = BuildCore(
                query.Predicate,
                [],
                null,
                null,
                string.Join(", ", projectedColumns),
                projection.Parameters);
            return BuildDistinct(source);
        }

        var where = TranslatePredicate(query.Predicate, "w");
        var orderings = TranslateOrderingExpressions(StableOrder(query.Orderings), "o");
        var orderingColumns = orderings
            .Select((ordering, index) => $"{ordering.Sql} AS [ordered_{index}]")
            .ToArray();
        var sourceSelect = string.Join(", ", projectedColumns.Concat(orderingColumns));
        var sourceSql =
            $"SELECT {sourceSelect} FROM {metadata.QuotedTableName}{where.Sql}";
        var partition = string.Join(
            ", ",
            Enumerable.Range(0, projectedColumns.Length).Select(index => $"[projected_{index}]"));
        var rankedOrder = string.Join(
            ", ",
            orderings.Select((order, index) =>
                $"[ordered_{index}]{(order.Descending ? " DESC" : " ASC")}"));
        var projectedResult = string.Join(
            ", ",
            Enumerable.Range(0, projectedColumns.Length).Select(index => $"[projected_{index}]"));
        var sql =
            $"SELECT {projectedResult} FROM (" +
            $"SELECT [paged].*, ROW_NUMBER() OVER " +
            $"(PARTITION BY {partition} ORDER BY {rankedOrder}) AS [row_number] " +
            $"FROM ({sourceSql}) AS [paged]) AS [ranked] " +
            $"WHERE [row_number] = 1 ORDER BY {rankedOrder}" +
            TranslatePagination(query.Limit, query.Offset);
        var parameters = projection.Parameters
            .Concat(where.Parameters)
            .Concat(orderings.SelectMany(order => order.Parameters))
            .ToArray();

        return new SqlServerCommand(sql, parameters);
    }

    public SqlServerCommand BuildDistinct(SqlServerCommand query) =>
        new($"SELECT DISTINCT * FROM ({query.Sql}) AS [distinct_query]", query.Parameters);

    public SqlServerCommand BuildAggregate<TResult>(
        IQuery<TEntity> query,
        Expression<Func<TEntity, TResult>> selector,
        string aggregate)
    {
        var translation = new SqlServerExpressionTranslator<TEntity>(
            selector,
            metadata,
            "a")
            .Translate(selector.Body);
        var source = BuildCore(
            query.Predicate,
            query.Limit.HasValue || query.Offset.HasValue ? query.Orderings : [],
            query.Limit,
            query.Offset,
            $"{translation.Sql} AS [aggregate_value]",
            translation.Parameters);
        return new SqlServerCommand(
            $"SELECT {aggregate}([aggregate_value]) FROM ({source.Sql}) AS [aggregate_query]",
            source.Parameters);
    }

    public SqlServerCommand BuildCount(SqlServerCommand query) =>
        new($"SELECT COUNT_BIG(*) FROM ({query.Sql}) AS [count_query]", query.Parameters);

    public SqlServerCommand BuildCount(IQuery<TEntity> query) =>
        BuildFilteredCount(query.Predicate);

    public SqlServerCommand BuildCount<TResult>(
        SqlServerProjection<TEntity, TResult> projection,
        IQuery<TEntity, TResult> query)
    {
        var countSource = BuildCore(
            query.Predicate,
            [],
            null,
            null,
            projection.Sql,
            projection.Parameters);
        return BuildCount(countSource);
    }

    public SqlServerCommand BuildExists(SqlServerCommand query) =>
        new($"SELECT CAST(CASE WHEN EXISTS ({query.Sql}) THEN 1 ELSE 0 END AS bit)", query.Parameters);

    public SqlServerCommand BuildExists(IQuery<TEntity> query)
    {
        var existsSource = query.Limit.HasValue || query.Offset.HasValue
            ? Build(query)
            : BuildCore(query.Predicate, [], null, null, SelectColumns, []);
        return BuildExists(existsSource);
    }

    public SqlServerCommand BuildExists<TResult>(
        SqlServerProjection<TEntity, TResult> projection,
        IQuery<TEntity, TResult> query)
    {
        var existsSource = query.Limit.HasValue || query.Offset.HasValue
            ? Build(projection, query)
            : BuildCore(
                query.Predicate,
                [],
                null,
                null,
                projection.Sql,
                projection.Parameters);
        return BuildExists(existsSource);
    }

    public SqlServerCommand BuildSingle(IQuery<TEntity> query) =>
        BuildCore(query.Predicate, [], null, null, SelectColumns, [], single: true);

    public SqlServerCommand BuildSingle<TResult>(
        IQuery<TEntity, TResult> query,
        SqlServerProjection<TEntity, TResult> projection) =>
        BuildCore(query.Predicate, [], null, null, projection.Sql, projection.Parameters, single: true);

    internal SqlServerCommand BuildFilteredCount(Expression<Func<TEntity, bool>>? predicate)
    {
        var where = TranslatePredicate(predicate, "w");
        return new($"SELECT COUNT_BIG(*) FROM {metadata.QuotedTableName}{where.Sql}", where.Parameters);
    }

    private SqlServerCommand BuildCore(
        Expression<Func<TEntity, bool>>? predicate,
        IReadOnlyList<IQueryOrder<TEntity>> orderings,
        int? limit,
        int? offset,
        string select,
        IReadOnlyList<(string Name, object? Value)> initialParameters,
        bool single = false)
    {
        var where = TranslatePredicate(predicate, "w");
        var order = TranslateOrderings(limit.HasValue || offset.HasValue
            ? StableOrder(orderings) : orderings, "o");
        var parameters = initialParameters.Count == 0 && order.Parameters.Count == 0
            ? where.Parameters
            : initialParameters.Concat(where.Parameters).Concat(order.Parameters).ToArray();
        var sql =
            $"SELECT {(single ? "TOP (2) " : string.Empty)}{select} FROM {metadata.QuotedTableName}" +
            where.Sql +
            order.Sql +
            TranslatePagination(limit, offset);
        return new SqlServerCommand(sql, parameters);
    }

    private SqlServerClause TranslatePredicate(
        Expression<Func<TEntity, bool>>? predicate,
        string parameterPrefix,
        bool conjunction = false)
    {
        if (predicate is null)
        {
            return new SqlServerClause(string.Empty, []);
        }

        var translator = new SqlServerExpressionTranslator<TEntity>(
            predicate, metadata, parameterPrefix);
        var sql = translator.TranslatePredicate(predicate.Body);
        return new SqlServerClause(conjunction ? $" AND ({sql})" : $" WHERE {sql}", translator.Parameters);
    }

    private IReadOnlyList<IQueryOrder<TEntity>> StableOrder(IReadOnlyList<IQueryOrder<TEntity>> orderings)
    {
        return QueryPaging.Stable(orderings, RelationalMapping<TEntity>.KeySelectors);
    }

    private SqlServerClause TranslateOrderings(
        IReadOnlyList<IQueryOrder<TEntity>> orderings,
        string parameterPrefix)
    {
        if (orderings.Count == 0)
        {
            return new SqlServerClause(string.Empty, []);
        }

        var translated = TranslateOrderingExpressions(orderings, parameterPrefix);
        return new SqlServerClause(
            $" ORDER BY {string.Join(", ", translated.Select(ordering =>
                $"{ordering.Sql}{(ordering.Descending ? " DESC" : " ASC")}"))}",
            translated.SelectMany(ordering => ordering.Parameters).ToArray());
    }

    private IReadOnlyList<SqlServerOrdering> TranslateOrderingExpressions(
        IReadOnlyList<IQueryOrder<TEntity>> orderings,
        string parameterPrefix) =>
        orderings.Select((ordering, index) =>
        {
            var selector = ordering.KeySelectorExpression ?? throw new NotSupportedException(
                $"Ordering type '{ordering.GetType().Name}' does not expose a SQL sort expression.");
            var descending = ordering.Descending;

            var translation = new SqlServerExpressionTranslator<TEntity>(
                    selector, metadata, $"{parameterPrefix}{index}_")
                .TranslateScalar(selector.Body);
            return new SqlServerOrdering(translation.Sql, descending, translation.Parameters);
        }).ToArray();

    private static string TranslatePagination(int? limit, int? offset)
    {
        if (limit is < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(limit));
        }

        if (offset is < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(offset));
        }

        if (!limit.HasValue && !offset.HasValue)
        {
            return string.Empty;
        }

        var result = $" OFFSET {offset ?? 0} ROWS";
        if (limit.HasValue)
        {
            result += $" FETCH NEXT {limit.Value} ROWS ONLY";
        }

        return result;
    }

    private static string BuildChangedCondition(SqlServerProperty property, string left, string right)
    {
        var comparison = $"{left} <> {right}";
        if (property.Property.PropertyType == typeof(string))
        {
            var leftText = $"CONVERT(nvarchar(max), {left})";
            var rightText = $"CONVERT(nvarchar(max), {right})";
            comparison = $"DATALENGTH({leftText}) <> DATALENGTH({rightText}) OR " +
                $"CONVERT(varbinary(max), {leftText}) <> CONVERT(varbinary(max), {rightText})";
        }

        return $"({comparison} OR {left} IS NULL AND {right} IS NOT NULL " +
            $"OR {left} IS NOT NULL AND {right} IS NULL)";
    }

    private static bool IsDefaultValue(object? value, Type type) =>
        value is null || value.Equals(Activator.CreateInstance(type));

    private string WrapIdentityInsert(string operation) =>
        $"SET IDENTITY_INSERT {metadata.QuotedTableName} ON; " +
        "BEGIN TRY " +
        operation +
        $" SET IDENTITY_INSERT {metadata.QuotedTableName} OFF; " +
        "END TRY " +
        "BEGIN CATCH " +
        $"SET IDENTITY_INSERT {metadata.QuotedTableName} OFF; " +
        "THROW; " +
        "END CATCH";

}

internal sealed record SqlServerClause(
    string Sql,
    IReadOnlyList<(string Name, object? Value)> Parameters);

internal sealed record SqlServerCommand(
    string Sql,
    IReadOnlyList<(string Name, object? Value)> Parameters);

internal sealed record SqlServerOrdering(
    string Sql,
    bool Descending,
    IReadOnlyList<(string Name, object? Value)> Parameters);
