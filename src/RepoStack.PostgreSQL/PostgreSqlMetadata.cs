using System.ComponentModel.DataAnnotations.Schema;
using System.Reflection;

namespace RepoStack.PostgreSQL;

internal sealed class PostgreSqlMetadata<TEntity> where TEntity : class
{
    private static readonly TableAttribute? Table = typeof(TEntity).GetCustomAttribute<TableAttribute>();
    private static PostgreSqlMetadata<TEntity>? lastMapping;

    internal static PostgreSqlMetadata<TEntity> Resolve(PostgreSqlOptions options)
    {
        // Resolvers may depend on the current tenant. Only reuse conventional columns,
        // and compare resolved names on every call. Keep at most one mapping per type.
        var schema = Table?.Schema ?? options.SchemaNameResolver(typeof(TEntity));
        var table = Table?.Name ?? options.TableNameResolver(typeof(TEntity));
        if (options.ColumnNameResolver != PostgreSqlOptions.DefaultColumnName)
            return new(options, schema, table);

        var cached = Volatile.Read(ref lastMapping);
        if (cached is not null && cached.SchemaName == schema && cached.TableName == table)
            return cached;
        var mapping = new PostgreSqlMetadata<TEntity>(options, schema, table);
        Volatile.Write(ref lastMapping, mapping);
        return mapping;
    }

    public PostgreSqlMetadata(PostgreSqlOptions options)
        : this(options, Table?.Schema ?? options.SchemaNameResolver(typeof(TEntity)),
            Table?.Name ?? options.TableNameResolver(typeof(TEntity))) { }

    private PostgreSqlMetadata(PostgreSqlOptions options, string? schema, string table)
    {
        var type = typeof(TEntity);
        SchemaName = schema;
        TableName = table;
        if (string.IsNullOrWhiteSpace(TableName))
        {
            throw new InvalidOperationException($"The PostgreSQL table name for {type.FullName} is empty.");
        }

        Properties = RelationalMapping<TEntity>.Properties
            .Select(item => new PostgreSqlProperty(
                item.Property,
                item.ColumnName ?? options.ColumnNameResolver(item.Property),
                item.IsKey, item.IsGenerated, item.IsKey && item.IsIdentity))
            .ToArray();

        SelectColumns = string.Join(", ", Properties.Select(property => property.QuotedColumnName));
        KeyProperties = Properties.Where(property => property.IsKey).ToArray();
        if (KeyProperties.Count == 0)
        {
            throw new InvalidOperationException(
                $"No key was found for {type.FullName}. Add [Key] or expose an Id/{type.Name}Id property.");
        }

        QuotedTableName = string.IsNullOrWhiteSpace(SchemaName)
            ? PostgreSqlNaming.QuoteIdentifier(TableName)
            : $"{PostgreSqlNaming.QuoteIdentifier(SchemaName)}.{PostgreSqlNaming.QuoteIdentifier(TableName)}";
    }

    internal string SelectColumns { get; }
    public string? SchemaName { get; }

    public string TableName { get; }

    public string QuotedTableName { get; }

    public IReadOnlyList<PostgreSqlProperty> Properties { get; }

    public IReadOnlyList<PostgreSqlProperty> KeyProperties { get; }

    public PostgreSqlProperty GetProperty(MemberInfo member)
    {
        for (var i = 0; i < Properties.Count; i++)
        {
            if (Properties[i].Property == member)
                return Properties[i];
        }
        throw new NotSupportedException(
            $"Member '{member.Name}' on '{typeof(TEntity).Name}' is not a mapped PostgreSQL column.");
    }
}

internal sealed record PostgreSqlProperty(
    PropertyInfo Property,
    string ColumnName,
    bool IsKey,
    bool IsGenerated,
    bool IsIdentity)
{
    public string QuotedColumnName { get; } = PostgreSqlNaming.QuoteIdentifier(ColumnName);
}
