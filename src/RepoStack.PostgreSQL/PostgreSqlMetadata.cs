using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Reflection;

namespace RepoStack.PostgreSQL;

internal sealed class PostgreSqlMetadata<TEntity> where TEntity : class
{
    public PostgreSqlMetadata(PostgreSqlOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        var type = typeof(TEntity);
        var tableAttribute = type.GetCustomAttribute<TableAttribute>();
        SchemaName = tableAttribute?.Schema ?? options.SchemaNameResolver(type);
        TableName = tableAttribute?.Name ?? options.TableNameResolver(type);

        if (string.IsNullOrWhiteSpace(TableName))
        {
            throw new InvalidOperationException($"The PostgreSQL table name for {type.FullName} is empty.");
        }

        var mappedProperties = type
            .GetProperties(BindingFlags.Instance | BindingFlags.Public)
            .Where(property =>
                property.GetMethod is not null &&
                property.SetMethod is not null &&
                property.GetIndexParameters().Length == 0 &&
                property.GetCustomAttribute<NotMappedAttribute>() is null)
            .ToArray();
        var explicitKeys = mappedProperties.Where(property => property.IsDefined(typeof(KeyAttribute))).ToHashSet();
        Properties = mappedProperties
            .Select(property => new PostgreSqlProperty(
                property,
                property.GetCustomAttribute<ColumnAttribute>()?.Name ?? options.ColumnNameResolver(property),
                explicitKeys.Count > 0 ? explicitKeys.Contains(property) : IsConventionKey(property, type),
                IsGenerated(property),
                IsIdentity(property)))
            .ToArray();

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

    public string? SchemaName { get; }

    public string TableName { get; }

    public string QuotedTableName { get; }

    public IReadOnlyList<PostgreSqlProperty> Properties { get; }

    public IReadOnlyList<PostgreSqlProperty> KeyProperties { get; }

    public PostgreSqlProperty GetProperty(MemberInfo member)
    {
        var property = Properties.FirstOrDefault(candidate => candidate.Property == member);
        if (property is null)
        {
            throw new NotSupportedException(
                $"Member '{member.Name}' on '{typeof(TEntity).Name}' is not a mapped PostgreSQL column.");
        }

        return property;
    }

    private static bool IsConventionKey(PropertyInfo property, Type entityType) =>
        property.Name.Equals("Id", StringComparison.OrdinalIgnoreCase) ||
        property.Name.Equals($"{entityType.Name}Id", StringComparison.OrdinalIgnoreCase);

    private static bool IsGenerated(PropertyInfo property)
    {
        var attribute = property.GetCustomAttribute<DatabaseGeneratedAttribute>();
        if (attribute is not null)
        {
            return attribute.DatabaseGeneratedOption != DatabaseGeneratedOption.None;
        }

        return false;
    }

    private static bool IsIdentity(PropertyInfo property) =>
        property.GetCustomAttribute<DatabaseGeneratedAttribute>()
            ?.DatabaseGeneratedOption == DatabaseGeneratedOption.Identity;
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
