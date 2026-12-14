using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Data.Common;
using System.Linq.Expressions;
using System.Reflection;

namespace RepoStack;

internal sealed record MappedProperty(PropertyInfo Property, bool IsKey, bool IsGenerated, bool IsIdentity)
{
    internal string? ColumnName { get; } = Property.GetCustomAttribute<ColumnAttribute>()?.Name;
}

internal static class RelationalMapping<TEntity>
{
    internal static readonly IReadOnlyList<MappedProperty> Properties = Discover();

    private static readonly MappedProperty[] Keys = Properties.Where(p => p.IsKey).ToArray();

    internal static readonly LambdaExpression[] KeySelectors = CreateKeySelectors();

    private static LambdaExpression[] CreateKeySelectors()
    {
        var row = Expression.Parameter(typeof(TEntity), "row");
        return Keys.Select(key => Expression.Lambda(Expression.Property(row, key.Property), row)).ToArray();
    }

    internal static void ValidateKeys(TEntity[] entities, bool upsert)
    {
        MutationTransaction.RequireUniqueKeys(entities
            .Select(entity => Keys.Select(key => key.Property.GetValue(entity)).ToArray())
            .Where(values => !upsert || !Keys.Zip(values).Any(pair =>
                pair.First.IsGenerated && IsDefault(pair.Second))));
    }

    private static bool IsDefault(object? value) =>
        value is null || value.GetType().IsValueType && value.Equals(Activator.CreateInstance(value.GetType()));

    private static MappedProperty[] Discover()
    {
        var type = typeof(TEntity);
        var mappedProperties = type
            .GetProperties(BindingFlags.Instance | BindingFlags.Public)
            .Where(property =>
                property.GetMethod is not null &&
                property.SetMethod is not null &&
                property.GetIndexParameters().Length == 0 &&
                property.GetCustomAttribute<NotMappedAttribute>() is null)
            .ToArray();
        var explicitKeys = mappedProperties.Where(property => property.IsDefined(typeof(KeyAttribute))).ToHashSet();
        return mappedProperties.Select(property => new MappedProperty(
            property, explicitKeys.Count > 0 ? explicitKeys.Contains(property) : IsConventionKey(property, type),
            IsGenerated(property), IsIdentity(property))).ToArray();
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

// Both SQL providers select mapped columns in discovery order. Compile once per
// entity type, independently of schema, table and column naming conventions.
internal static class EntityMaterializer<TEntity> where TEntity : class
{
    private static readonly Action<TEntity, DbDataReader> Populate = CreatePopulator();

    internal static TEntity Read(DbDataReader reader)
    {
        var entity = Activator.CreateInstance<TEntity>();
        Populate(entity, reader);
        return entity;
    }

    private static Action<TEntity, DbDataReader> CreatePopulator()
    {
        var entity = Expression.Parameter(typeof(TEntity), "entity");
        var reader = Expression.Parameter(typeof(DbDataReader), "reader");
        var assignments = RelationalMapping<TEntity>.Properties.Select((mapping, index) =>
        {
            var property = mapping.Property;
            var value = Expression.Call(typeof(ProjectionMaterializer<TEntity>),
                nameof(ProjectionMaterializer<TEntity>.Read), [property.PropertyType],
                reader, Expression.Constant(index));
            return Expression.Call(entity, property.SetMethod!, value);
        });
        return Expression.Lambda<Action<TEntity, DbDataReader>>(
            Expression.Block(assignments), entity, reader).Compile();
    }
}
