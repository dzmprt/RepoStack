using System.Linq.Expressions;
using System.Reflection;

namespace RepoStack.PostgreSQL;

internal sealed class PostgreSqlQueryBuilder<TEntity> where TEntity : class
{
    private readonly PostgreSqlMetadata<TEntity> metadata;

    public PostgreSqlQueryBuilder(PostgreSqlMetadata<TEntity> metadata)
    {
        this.metadata = metadata;
    }

    public string SelectColumns => metadata.SelectColumns;

    public PostgreSqlCommand Build<TResult>(
        IQuery<TEntity, TResult> query,
        PostgreSqlProjection<TEntity, TResult>? projection = null)
    {
        projection ??= PostgreSqlProjection<TEntity, TResult>.Create(query.Selector, metadata);
        return BuildCore(query.Predicate, query.Orderings, query.Limit, query.Offset, projection.Sql, projection.Parameters);
    }

    public PostgreSqlCommand Build(IQuery<TEntity> query) =>
        BuildCore(query.Predicate, query.Orderings, query.Limit, query.Offset, SelectColumns, []);

    public PostgreSqlCommand Build<TResult>(
        PostgreSqlProjection<TEntity, TResult> projection,
        IQuery<TEntity, TResult> query) =>
        BuildCore(query.Predicate, query.Orderings, query.Limit, query.Offset, projection.Sql, projection.Parameters);

    public PostgreSqlCommand BuildFirst(IQuery<TEntity> query) =>
        BuildCore(query.Predicate, query.Orderings, 1, null, SelectColumns, []);

    public PostgreSqlCommand BuildFirst<TResult>(
        PostgreSqlProjection<TEntity, TResult> projection,
        IQuery<TEntity, TResult> query) =>
        BuildCore(query.Predicate, query.Orderings, 1, null, projection.Sql, projection.Parameters);

    public PostgreSqlCommand BuildDelete(IQuery<TEntity> query)
    {
        if (query.Orderings.Count == 0 && !query.Limit.HasValue && !query.Offset.HasValue)
        {
            var where = TranslatePredicate(query.Predicate, "w");
            return new PostgreSqlCommand(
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
        return new PostgreSqlCommand(
            $"DELETE FROM {metadata.QuotedTableName} AS delete_target USING ({matches.Sql}) AS matched " +
            $"WHERE {string.Join(" AND ", keys.Select(key =>
                $"delete_target.{key.QuotedColumnName} = matched.{key.QuotedColumnName}"))}",
            matches.Parameters);
    }

    public PostgreSqlCommand BuildDeleteSelection(Expression<Func<TEntity, bool>>? predicate)
    {
        var where = TranslatePredicate(predicate, "w");
        return new PostgreSqlCommand(
            $"SELECT {SelectColumns} FROM {metadata.QuotedTableName}{where.Sql} LIMIT 2 FOR UPDATE",
            where.Parameters);
    }

    public PostgreSqlCommand BuildDeleteEntity(TEntity entity, Expression<Func<TEntity, bool>>? predicate)
    {
        var keys = metadata.KeyProperties
            .Select((property, index) => (
                property.QuotedColumnName,
                Parameter: (Name: $"d{index}", Value: property.Property.GetValue(entity))))
            .ToArray();
        var filter = TranslatePredicate(predicate, "w", conjunction: true);
        return new PostgreSqlCommand(
            $"DELETE FROM {metadata.QuotedTableName} WHERE " +
            string.Join(" AND ", keys.Select(key => $"{key.QuotedColumnName} = @{key.Parameter.Name}")) +
            filter.Sql,
            keys.Select(key => key.Parameter).Concat(filter.Parameters).ToArray());
    }

    public PostgreSqlCommand BuildUpdateLock(TEntity entity)
    {
        var keys = metadata.KeyProperties
            .Select((property, index) => (
                property.QuotedColumnName,
                Parameter: (Name: $"k{index}", Value: property.Property.GetValue(entity))))
            .ToArray();
        return new PostgreSqlCommand(
            $"SELECT 1 FROM {metadata.QuotedTableName} WHERE " +
            string.Join(" AND ", keys.Select(key => $"{key.QuotedColumnName} = @{key.Parameter.Name}")) +
            " FOR UPDATE",
            keys.Select(key => key.Parameter).ToArray());
    }

    public PostgreSqlCommand BuildUpsert(TEntity entity)
    {
        ArgumentNullException.ThrowIfNull(entity);

        var setProperties = metadata.Properties
            .Where(property => !property.IsKey && !property.IsGenerated)
            .ToArray();

        var insertProperties = metadata.Properties
            .Where(property =>
                !property.IsGenerated ||
                property.IsIdentity && property.IsKey && !IsDefaultValue(
                    property.Property.GetValue(entity),
                    property.Property.PropertyType))
            .ToArray();
        var parameters = insertProperties
            .Select((property, index) => (
                Name: $"u{index}",
                Value: property.Property.GetValue(entity)))
            .ToArray();
        var generatedKeys = metadata.KeyProperties.Where(key => key.IsGenerated).ToArray();
        var returning = generatedKeys.Length == 0
            ? string.Empty
            : $" RETURNING {string.Join(", ", generatedKeys.Select(key => key.QuotedColumnName))}";
        var insert = insertProperties.Length == 0
            ? "DEFAULT VALUES"
            : $"({string.Join(", ", insertProperties.Select(property => property.QuotedColumnName))}) " +
              $"VALUES ({string.Join(", ", parameters.Select(parameter => $"@{parameter.Name}"))})";
        var conflict = string.Join(", ", metadata.KeyProperties.Select(
            property => property.QuotedColumnName));
        var conflictAction = setProperties.Length == 0
            ? "DO NOTHING"
            : $"DO UPDATE SET {string.Join(", ", setProperties.Select(
                property =>
                    $"{property.QuotedColumnName} = EXCLUDED.{property.QuotedColumnName}"))} " +
              $"WHERE ({string.Join(" OR ", setProperties.Select(property =>
                  $"target.{property.QuotedColumnName} " +
                  $"IS DISTINCT FROM EXCLUDED.{property.QuotedColumnName}"))})";

        var upsert = new PostgreSqlCommand(
            $"INSERT INTO {metadata.QuotedTableName} AS target {insert} " +
            $"ON CONFLICT ({conflict}) {conflictAction}{returning}",
            parameters);
        var explicitIdentityParameters = insertProperties
            .Select((property, index) => (Property: property, Parameter: parameters[index]))
            .Where(item => item.Property.IsIdentity &&
                           item.Property.IsKey &&
                           !IsDefaultValue(
                               item.Property.Property.GetValue(entity),
                               item.Property.Property.PropertyType))
            .ToArray();
        if (explicitIdentityParameters.Length == 0)
        {
            return upsert;
        }

        var returnedColumns = generatedKeys
            .Select(key => key.QuotedColumnName)
            .ToArray();
        var cteInsert = upsert.Sql.Replace(
            returning,
            $" RETURNING {string.Join(", ", returnedColumns)}",
            StringComparison.Ordinal);
        var sequenceSync = string.Join(
            " CROSS JOIN ",
            explicitIdentityParameters.Select((item, index) =>
                $"(SELECT CASE WHEN last_value >= minimum_value THEN last_value " +
                $"ELSE setval(sequence_name, minimum_value, true) END " +
                $"FROM (SELECT pg_get_serial_sequence(@identity_table, @identity_column_{index})::regclass AS sequence_name, " +
                $"GREATEST(COALESCE((SELECT MAX({item.Property.QuotedColumnName}) " +
                $"FROM {metadata.QuotedTableName}), 0), @{item.Parameter.Name}) AS minimum_value) AS sequence_target " +
                $"CROSS JOIN LATERAL (SELECT pg_sequence_last_value(sequence_name) AS last_value) AS sequence_state) " +
                $"AS sequence_sync_{index}"));
        var sql =
            $"WITH upserted AS ({cteInsert}) " +
            $" , sequence_sync_cte AS (SELECT * FROM {sequenceSync}) " +
            $"SELECT {string.Join(", ", returnedColumns.Select(column => $"upserted.{column}"))} " +
            "FROM sequence_sync_cte LEFT JOIN upserted ON TRUE";

        var sequenceParameters = explicitIdentityParameters.Select((item, index) =>
            (Name: $"identity_column_{index}", Value: (object?)item.Property.ColumnName));
        return new PostgreSqlCommand(
            sql,
            upsert.Parameters.Append(("identity_table", metadata.QuotedTableName))
                .Concat(sequenceParameters).ToArray());
    }

    public PostgreSqlCommand BuildUnfiltered() =>
        new($"SELECT {SelectColumns} FROM {metadata.QuotedTableName}", []);

    public PostgreSqlCommand BuildCount(PostgreSqlCommand query) =>
        new($"SELECT COUNT(*) FROM ({query.Sql}) AS count_query", query.Parameters);

    public PostgreSqlCommand BuildDistinct(PostgreSqlCommand query) =>
        new($"SELECT DISTINCT * FROM ({query.Sql}) AS distinct_query", query.Parameters);

    public PostgreSqlCommand BuildDistinct(IQuery<TEntity> query)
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
            PostgreSqlProjection<TEntity, TEntity>.Create(projectedQuery.Selector, metadata),
            projectedQuery);
    }

    public PostgreSqlCommand BuildDistinct<TResult>(
        PostgreSqlProjection<TEntity, TResult> projection,
        IQuery<TEntity, TResult> query)
    {
        if (query.Orderings.Count == 0 && !query.Limit.HasValue && !query.Offset.HasValue)
        {
            var source = BuildCore(
                query.Predicate,
                [],
                null,
                null,
                projection.Sql,
                projection.Parameters);
            return BuildDistinct(source);
        }

        var where = TranslatePredicate(query.Predicate, "w");
        var orderings = TranslateOrderingExpressions(StableOrder(query.Orderings), "o");
        var projectedColumns = projection.Expressions
            .Select((expression, index) => $"{expression} AS \"projected_{index}\"")
            .ToArray();
        var orderingColumns = orderings
            .Select((ordering, index) => $"{ordering.Sql} AS \"ordered_{index}\"")
            .ToArray();
        var sourceSelect = string.Join(", ", projectedColumns.Concat(orderingColumns));
        var sourceSql =
            $"SELECT {sourceSelect} FROM {metadata.QuotedTableName}{where.Sql}";
        var partition = string.Join(
            ", ",
            Enumerable.Range(0, projectedColumns.Length).Select(index => $"\"projected_{index}\""));
        var rankedOrder = string.Join(
            ", ",
            orderings.Select((order, index) =>
                $"\"ordered_{index}\" {order.Direction}"));
        var projectedResult = string.Join(
            ", ",
            Enumerable.Range(0, projectedColumns.Length).Select(index => $"\"projected_{index}\""));
        var sql =
            $"SELECT {projectedResult} FROM (" +
            $"SELECT paged.*, ROW_NUMBER() OVER (PARTITION BY {partition} ORDER BY {rankedOrder}) AS \"row_number\" " +
            $"FROM ({sourceSql}) AS paged) AS ranked " +
            $"WHERE \"row_number\" = 1 ORDER BY {rankedOrder}" +
            TranslatePagination(query.Limit, query.Offset);
        var parameters = projection.Parameters
            .Concat(where.Parameters)
            .Concat(orderings.SelectMany(order => order.Parameters))
            .ToArray();

        return new PostgreSqlCommand(sql, parameters);
    }

    public PostgreSqlCommand BuildAggregate<TResult>(
        IQuery<TEntity> query,
        Expression<Func<TEntity, TResult>> selector,
        string aggregate)
    {
        var translation = new PostgreSqlExpressionTranslator<TEntity>(
            selector,
            metadata,
            "a")
            .Translate(selector.Body);
        var source = BuildCore(
            query.Predicate,
            query.Orderings,
            query.Limit,
            query.Offset,
            $"{translation.Sql} AS \"aggregate_value\"",
            translation.Parameters);
        return new PostgreSqlCommand(
            $"SELECT {aggregate}(\"aggregate_value\") FROM ({source.Sql}) AS aggregate_query",
            source.Parameters);
    }

    public PostgreSqlCommand BuildExists(PostgreSqlCommand query) =>
        new($"SELECT EXISTS ({query.Sql})", query.Parameters);

    public PostgreSqlCommand BuildSingle(IQuery<TEntity> query) =>
        BuildCore(query.Predicate, [], null, null, SelectColumns, [], single: true);

    public PostgreSqlCommand BuildSingle<TResult>(
        IQuery<TEntity, TResult> query, PostgreSqlProjection<TEntity, TResult> projection) =>
        BuildCore(query.Predicate, [], null, null, projection.Sql, projection.Parameters, single: true);

    internal PostgreSqlCommand BuildFilteredCount(Expression<Func<TEntity, bool>>? predicate)
    {
        var where = TranslatePredicate(predicate, "w");
        return new($"SELECT COUNT(*) FROM {metadata.QuotedTableName}{where.Sql}", where.Parameters);
    }

    private PostgreSqlCommand BuildCore(
        System.Linq.Expressions.Expression<Func<TEntity, bool>>? predicate,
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
            $"SELECT {select} FROM {metadata.QuotedTableName}" +
            where.Sql +
            order.Sql +
            (single ? " LIMIT 2" : TranslatePagination(limit, offset));
        return new PostgreSqlCommand(sql, parameters);
    }

    private PostgreSqlClause TranslatePredicate(
        Expression<Func<TEntity, bool>>? predicate,
        string parameterPrefix,
        bool conjunction = false)
    {
        if (predicate is null)
        {
            return new PostgreSqlClause(string.Empty, []);
        }

        var translation = new PostgreSqlExpressionTranslator<TEntity>(
            predicate, metadata, parameterPrefix).Translate(predicate.Body);
        return new PostgreSqlClause(
            conjunction ? $" AND ({translation.Sql})" : $" WHERE {translation.Sql}",
            translation.Parameters);
    }

    private IReadOnlyList<IQueryOrder<TEntity>> StableOrder(IReadOnlyList<IQueryOrder<TEntity>> orderings)
    {
        return QueryPaging.Stable(orderings, RelationalMapping<TEntity>.KeySelectors);
    }

    private PostgreSqlClause TranslateOrderings(
        IReadOnlyList<IQueryOrder<TEntity>> orderings,
        string parameterPrefix)
    {
        if (orderings.Count == 0)
        {
            return new PostgreSqlClause(string.Empty, []);
        }

        var translated = TranslateOrderingExpressions(orderings, parameterPrefix);
        return new PostgreSqlClause(
            $" ORDER BY {string.Join(", ", translated.Select(ordering =>
                $"{ordering.Sql} {ordering.Direction}"))}",
            translated.SelectMany(ordering => ordering.Parameters).ToArray());
    }

    private IReadOnlyList<PostgreSqlOrdering> TranslateOrderingExpressions(
        IReadOnlyList<IQueryOrder<TEntity>> orderings,
        string parameterPrefix) =>
        orderings.Select((ordering, index) =>
        {
            var selector = ordering.KeySelectorExpression ?? throw new NotSupportedException(
                $"Ordering type '{ordering.GetType().Name}' does not expose a SQL sort expression.");
            var type = selector.ReturnType;
            var nullable = !type.IsValueType || Nullable.GetUnderlyingType(type) != null;
            var direction = ordering.Descending
                ? (nullable ? "DESC NULLS LAST" : "DESC")
                : (nullable ? "ASC NULLS FIRST" : "ASC");

            var translation = new PostgreSqlExpressionTranslator<TEntity>(
                    selector, metadata, $"{parameterPrefix}{index}_")
                .Translate(selector.Body);
            return new PostgreSqlOrdering(translation.Sql, direction, translation.Parameters);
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

        var result = limit.HasValue ? $" LIMIT {limit.Value}" : string.Empty;
        if (offset.HasValue)
        {
            result += $" OFFSET {offset.Value}";
        }

        return result;
    }

    private static bool IsDefaultValue(object? value, Type type) =>
        value is null || value.Equals(Activator.CreateInstance(type));
}

internal sealed record PostgreSqlClause(
    string Sql,
    IReadOnlyList<(string Name, object? Value)> Parameters);

internal sealed record PostgreSqlCommand(
    string Sql,
    IReadOnlyList<(string Name, object? Value)> Parameters);

internal sealed record PostgreSqlOrdering(
    string Sql,
    string Direction,
    IReadOnlyList<(string Name, object? Value)> Parameters);
