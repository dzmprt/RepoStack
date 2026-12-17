using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Query;

namespace RepoStack.EntityFrameworkCore;

/// <summary>
/// Builds one conditional UPDATE using the mapped key, concurrency tokens and writable properties.
/// </summary>
internal static class ConditionalUpdate<TEntity> where TEntity : class
{
    // Cache typed selectors per EF model. Each invocation supplies its own tracked values.
    private static readonly ConditionalWeakTable<IEntityType, UpdateProperty[]> _updateProperties = [];

    internal static List<EntityEntry> GetEntries(EntityEntry<TEntity> root, IEnumerable<EntityEntry> tracked)
    {
        List<EntityEntry> entries = [root];
        List<EntityEntry>? owned = null;
        foreach (var candidate in tracked)
        {
            if (candidate.Metadata.IsOwned())
            {
                (owned ??= []).Add(candidate);
            }
            else if (candidate.State == EntityState.Added)
            {
                throw new InvalidOperationException("Insert new related entities explicitly before referencing them.");
            }
        }

        if (owned is null)
        {
            return entries;
        }

        // Follow ownership keys, not CLR types. Two roots can own instances of the same type.
        var pending = new Queue<(EntityEntry Entry, bool InRootRow)>();
        pending.Enqueue((root, true));
        var visited = new HashSet<EntityEntry>();
        while (pending.TryDequeue(out var current))
        {
            var (parent, parentInRootRow) = current;
            foreach (var child in owned)
            {
                var ownership = child.Metadata.FindOwnership()!;
                if (!ownership.PrincipalEntityType.IsAssignableFrom(parent.Metadata) ||
                    !MatchesOwner(parent, child, ownership) || !visited.Add(child))
                {
                    continue;
                }

                var inRootRow = parentInRootRow && ownership.IsUnique && ownership.PrincipalToDependent is not null &&
                    child.Metadata.GetTableName() == root.Metadata.GetTableName() &&
                    child.Metadata.GetSchema() == root.Metadata.GetSchema();
                if (inRootRow)
                {
                    entries.Add(child);
                }
                else if (child.State != EntityState.Unchanged)
                {
                    throw new NotSupportedException("A conditional update can only write owned references stored in the root row.");
                }

                // An unchanged owner outside the root row can still have modified descendants.
                pending.Enqueue((child, inRootRow));
            }
        }
        return entries;
    }

    private static bool MatchesOwner(EntityEntry owner, EntityEntry child, IForeignKey ownership)
    {
        for (var i = 0; i < ownership.Properties.Count; i++)
        {
            var key = ownership.PrincipalKey.Properties[i];
            if (!key.GetKeyValueComparer().Equals(owner.CurrentValues[key], child.CurrentValues[ownership.Properties[i]]))
            {
                return false;
            }
        }
        return true;
    }

    internal static ValueTask<int> ExecuteAsync(IQueryable<TEntity> source, List<EntityEntry> entries,
        Expression<Func<TEntity, bool>> condition, CancellationToken cancellationToken)
    {
        var query = source.Where(condition);
        foreach (var entry in entries)
        {
            if (entry.State == EntityState.Added)
            {
                continue;
            }

            foreach (var property in Properties(entry.Metadata))
            {
                if (property.Match is not null)
                {
                    query = query.Where(property.Match(entry.OriginalValues));
                }
            }
        }

        return new ValueTask<int>(query.ExecuteUpdateAsync(setters =>
        {
            foreach (var entry in entries)
            {
                // A replaced owned reference has two tracked instances but only one set of columns.
                if (entry.State == EntityState.Deleted &&
                    entries.Any(other => other.Metadata == entry.Metadata && other.State == EntityState.Added))
                {
                    continue;
                }

                foreach (var property in Properties(entry.Metadata))
                {
                    property.Set?.Invoke(setters, entry);
                }
            }
        }, cancellationToken));
    }

    private static UpdateProperty[] Properties(IEntityType type)
    {
        return _updateProperties.GetValue(type, static metadata =>
            [.. GetUpdateMembers(metadata).Select(CreateUpdateProperty)]);
    }

    private static IEnumerable<IPropertyBase> GetUpdateMembers(IEntityType type)
    {
        foreach (var property in type.GetProperties())
        {
            yield return property;
        }

        foreach (var complex in type.GetComplexProperties())
        {
            var fields = complex.ComplexType.GetFlattenedProperties();
            // Passing the entire value preserves nulls for optional complex types.
            if (fields.All(p => p.GetAfterSaveBehavior() == PropertySaveBehavior.Save && !p.IsConcurrencyToken))
            {
                yield return complex;
            }
            else
            {
                foreach (var field in fields)
                {
                    yield return field;
                }
            }
        }
    }

    private sealed record UpdateProperty(
        Action<UpdateSettersBuilder<TEntity>, EntityEntry>? Set,
        Func<PropertyValues, Expression<Func<TEntity, bool>>>? Match);

    private static readonly MethodInfo _equalsMethod = typeof(object).GetMethod(nameof(Equals), [typeof(object), typeof(object)])!;

    private static UpdateProperty CreateUpdateProperty(IPropertyBase property)
    {
        // An optional owned reference is removed by setting every mapped column to SQL NULL.
        var valueType = property.ClrType;
        if (property.DeclaringType is IEntityType entity && entity.IsOwned() &&
            valueType.IsValueType && Nullable.GetUnderlyingType(valueType) is null && property is IProperty field && !field.IsKey())
        {
            valueType = typeof(Nullable<>).MakeGenericType(valueType);
        }

        return typeof(ConditionalUpdate<TEntity>)
            .GetMethod(nameof(BuildUpdateProperty), BindingFlags.Static | BindingFlags.NonPublic)!
            .MakeGenericMethod(valueType)
            .CreateDelegate<Func<IPropertyBase, UpdateProperty>>()(property);
    }

    private static UpdateProperty BuildUpdateProperty<TProperty>(IPropertyBase property)
    {
        var row = Expression.Parameter(typeof(TEntity), "row");
        var access = PropertyAccess(row, property, typeof(TProperty));
        var selector = Expression.Lambda<Func<TEntity, TProperty>>(access, row);
        var boxedAccess = Expression.Convert(access, typeof(object));

        void Set(UpdateSettersBuilder<TEntity> setters, EntityEntry entry)
        {
            if (entry.State == EntityState.Deleted)
            {
                setters.SetProperty(selector, default(TProperty)!);
                return;
            }
            var value = property is IProperty scalar ? entry.CurrentValues[scalar] : entry.Member(property).CurrentValue;
            setters.SetProperty(selector, (TProperty)value!);
        }

        Expression<Func<TEntity, bool>> Match(PropertyValues values)
        {
            var original = (TProperty)values[(IProperty)property]!;
            Expression<Func<object?>> value = () => original;
            var equals = Expression.Call(_equalsMethod, boxedAccess, value.Body);
            return Expression.Lambda<Func<TEntity, bool>>(equals, row);
        }

        if (property is not IProperty scalar)
        {
            return new UpdateProperty(Set, null);
        }

        return new UpdateProperty(
            scalar.GetAfterSaveBehavior() == PropertySaveBehavior.Save && !scalar.IsKey() ? Set : null,
            (scalar.IsPrimaryKey() && scalar.DeclaringType is IEntityType type && !type.IsOwned()) || scalar.IsConcurrencyToken ? Match : null);
    }

    private static MethodCallExpression PropertyAccess(ParameterExpression row, IPropertyBase property, Type? resultType = null)
    {
        // Use the entire path for nested complex properties, including repeated leaf names.
        Expression owner = property.DeclaringType switch
        {
            IComplexType complex => PropertyAccess(row, complex.ComplexProperty),
            IEntityType entity when entity.FindOwnership()?.PrincipalToDependent is { } navigation =>
                PropertyAccess(row, navigation),
            _ => row
        };
        return Expression.Call(typeof(EF), nameof(EF.Property), [resultType ?? property.ClrType],
            owner.Type.IsValueType ? Expression.Convert(owner, typeof(object)) : owner, Expression.Constant(property.Name));
    }
}
