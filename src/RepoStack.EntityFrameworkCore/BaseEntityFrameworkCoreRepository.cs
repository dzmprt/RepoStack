using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace RepoStack.EntityFrameworkCore;

public class BaseEntityFrameworkCoreRepository<TEntity> :
    BaseEntityFrameworkCoreProvider<TEntity>,
    IRepository<TEntity> where TEntity : class
{
    private readonly ITransactionManager transactionManager;
    private readonly EntityFrameworkCoreOptions options;

    public BaseEntityFrameworkCoreRepository(
        DbContext dbContext,
        ITransactionManager transactionManager,
        EntityFrameworkCoreOptions? options = null)
        : base(dbContext, false)
    {
        ArgumentNullException.ThrowIfNull(transactionManager);
        this.transactionManager = transactionManager;
        this.options = options ?? new EntityFrameworkCoreOptions();
    }

    public virtual async ValueTask AddAsync(TEntity entity, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entity);
        await ExecuteMutationAsync(async () =>
        {
            await BeginTransactionIfConfiguredAsync(cancellationToken);
            DbSet.Add(entity);
            await DbContext.SaveChangesAsync(cancellationToken);
        }, [entity]);
    }

    public virtual async ValueTask AddManyAsync(TEntity[] entities, CancellationToken cancellationToken)
    {
        ValidateBatch(entities, nameof(entities), "AddManyAsync");
        await ExecuteMutationAsync(async () =>
        {
            await BeginTransactionIfConfiguredAsync(cancellationToken);
            DbSet.AddRange(entities);
            await DbContext.SaveChangesAsync(cancellationToken);
        }, entities);
    }

    public virtual async ValueTask<int> DeleteAsync(IQuery<TEntity> specification, CancellationToken cancellationToken)
    {
        return await ExecuteMutationAsync(async () =>
        {
            var entity = await SingleAsync(specification, cancellationToken);
            await BeginTransactionIfConfiguredAsync(cancellationToken);
            DbSet.Remove(entity);
            await DbContext.SaveChangesAsync(cancellationToken);
            return 1;
        });
    }

    public virtual async ValueTask<int> DeleteManyAsync(IQuery<TEntity> specification, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(specification);
        if (specification.Orderings.Count == 0 &&
            !specification.Limit.HasValue &&
            !specification.Offset.HasValue)
        {
            return await ExecuteMutationAsync(async () =>
            {
                await BeginTransactionIfConfiguredAsync(cancellationToken);
                var query = NormalizeQuery(specification.ApplyQuery(DbSet.AsQueryable()));
                var matchingEntities = DbContext.ChangeTracker.Entries<TEntity>().Any()
                    ? await query.AsTracking().ToArrayAsync(cancellationToken)
                    : [];
                var affected = await query.ExecuteDeleteAsync(cancellationToken);
                foreach (var entity in matchingEntities)
                {
                    DbContext.Entry(entity).State = EntityState.Detached;
                }

                return affected;
            });
        }

        return await ExecuteMutationAsync(async () =>
        {
            var entities = await ToArrayAsync(specification, cancellationToken);
            await BeginTransactionIfConfiguredAsync(cancellationToken);
            DbSet.RemoveRange(entities);
            return await DbContext.SaveChangesAsync(cancellationToken);
        });
    }

    public virtual async ValueTask<int> UpdateAsync(TEntity entity, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entity);
        return await ExecuteMutationAsync(async () =>
        {
            var target = await ResolveUpdateTargetAsync(entity, cancellationToken);
            await BeginTransactionIfConfiguredAsync(cancellationToken);
            ApplyUpdate(entity, target);
            return await DbContext.SaveChangesAsync(cancellationToken);
        }, [entity]);
    }

    public virtual async ValueTask<int> UpdateManyAsync(TEntity[] entities, CancellationToken cancellationToken)
    {
        ValidateBatch(entities, nameof(entities), "UpdateManyAsync");
        return await ExecuteMutationAsync(async () =>
        {
            var targets = new EntityEntry<TEntity>[entities.Length];
            for (var index = 0; index < entities.Length; index++)
            {
                targets[index] = await ResolveUpdateTargetAsync(
                    entities[index],
                    cancellationToken);
                if (await targets[index].GetDatabaseValuesAsync(cancellationToken) is null)
                {
                    throw UpdateBatch.MissingEntity<TEntity>();
                }
            }

            await BeginTransactionIfConfiguredAsync(cancellationToken);
            for (var index = 0; index < entities.Length; index++)
            {
                ApplyUpdate(entities[index], targets[index]);
            }

            return await DbContext.SaveChangesAsync(cancellationToken);
        }, entities);
    }

    public virtual async ValueTask<int> UpsertAsync(
        TEntity entity,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entity);
        return await ExecuteMutationAsync(async () =>
        {
            await BeginTransactionIfConfiguredAsync(cancellationToken);
            await PrepareUpsertAsync(entity, cancellationToken);
            return await DbContext.SaveChangesAsync(cancellationToken);
        }, [entity]);
    }

    public virtual async ValueTask<int> UpsertManyAsync(
        TEntity[] entities,
        CancellationToken cancellationToken)
    {
        ValidateBatch(entities, nameof(entities), "UpsertManyAsync");

        return await ExecuteMutationAsync(async () =>
        {
            await BeginTransactionIfConfiguredAsync(cancellationToken);
            foreach (var entity in entities)
            {
                await PrepareUpsertAsync(entity, cancellationToken);
            }

            return await DbContext.SaveChangesAsync(cancellationToken);
        }, entities);
    }

    private async ValueTask BeginTransactionIfConfiguredAsync(CancellationToken cancellationToken)
    {
        if (options.StartTransactionsBeforeAnyModification)
        {
            await transactionManager.BeginTransactionIfNotExistsAsync(cancellationToken);
        }
    }

    private async ValueTask ExecuteMutationAsync(
        Func<Task> operation,
        IReadOnlyCollection<TEntity>? mutationEntities = null)
    {
        var snapshot = CaptureMutationState();
        try
        {
            await operation();
        }
        catch
        {
            RestoreMutationState(snapshot, mutationEntities ?? []);
            throw;
        }
    }

    private async ValueTask<int> ExecuteMutationAsync(
        Func<Task<int>> operation,
        IReadOnlyCollection<TEntity>? mutationEntities = null)
    {
        var snapshot = CaptureMutationState();
        try
        {
            return await operation();
        }
        catch
        {
            RestoreMutationState(snapshot, mutationEntities ?? []);
            throw;
        }
    }

    private MutationSnapshot[] CaptureMutationState()
    {
        DbContext.ChangeTracker.DetectChanges();
        return DbContext.ChangeTracker.Entries()
            .Select(entry => new MutationSnapshot(
                entry,
                entry.State,
                entry.OriginalValues.Clone(),
                entry.CurrentValues.Clone()))
            .ToArray();
    }

    private void RestoreMutationState(
        MutationSnapshot[] snapshot,
        IReadOnlyCollection<TEntity> mutationEntities)
    {
        var previousEntities = snapshot
            .Select(item => item.Entry.Entity)
            .ToHashSet(ReferenceEqualityComparer.Instance);
        foreach (var entry in DbContext.ChangeTracker.Entries().ToArray())
        {
            if (!previousEntities.Contains(entry.Entity))
            {
                entry.State = EntityState.Detached;
            }
        }

        var mutatedEntities = mutationEntities
            .ToHashSet(ReferenceEqualityComparer.Instance);
        foreach (var item in snapshot)
        {
            if (mutatedEntities.Contains(item.Entry.Entity))
            {
                RestoreValues(item);
                if (item.State == EntityState.Modified)
                {
                    item.Entry.State = EntityState.Detached;
                }
                continue;
            }

            RestoreValues(item);
        }
    }

    private static void RestoreValues(MutationSnapshot snapshot)
    {
        snapshot.Entry.State = snapshot.State;
        snapshot.Entry.OriginalValues.SetValues(snapshot.OriginalValues);
        snapshot.Entry.CurrentValues.SetValues(snapshot.CurrentValues);
        snapshot.Entry.State = snapshot.State;
    }

    private async ValueTask PrepareUpsertAsync(
        TEntity entity,
        CancellationToken cancellationToken)
    {
        var entityType = DbContext.Model.FindEntityType(typeof(TEntity))
            ?? throw new InvalidOperationException(
                $"Entity '{typeof(TEntity).Name}' is not part of the EF Core model.");
        var key = entityType.FindPrimaryKey()
            ?? throw new InvalidOperationException(
                $"Entity '{typeof(TEntity).Name}' does not have a primary key.");
        var entry = DbContext.Entry(entity);
        var keyValues = GetKeyValues(entity, entry, entityType, key);
        var hasUnsetGeneratedKey = key.Properties
            .Zip(keyValues)
            .Any(item => item.First.ValueGenerated != Microsoft.EntityFrameworkCore.Metadata.ValueGenerated.Never &&
                         IsDefaultValue(item.First.ClrType, item.Second));

        if (hasUnsetGeneratedKey)
        {
            DbSet.Add(entity);
            return;
        }

        var existing = await DbSet.FindAsync(keyValues, cancellationToken);
        if (existing is null)
        {
            DbSet.Add(entity);
            return;
        }

        if (ReferenceEquals(existing, entity))
        {
            DbContext.ChangeTracker.DetectChanges();
            return;
        }

        DbContext.Entry(existing).CurrentValues.SetValues(entity);
    }

    private async ValueTask<EntityEntry<TEntity>> ResolveUpdateTargetAsync(
        TEntity entity,
        CancellationToken cancellationToken)
    {
        var entry = DbContext.Entry(entity);
        if (entry.State is EntityState.Added or EntityState.Deleted)
        {
            throw new InvalidOperationException(
                $"Entity '{typeof(TEntity).Name}' is in state '{entry.State}' and cannot be updated.");
        }

        if (entry.State != EntityState.Detached)
        {
            return entry;
        }

        var entityType = DbContext.Model.FindEntityType(typeof(TEntity))
            ?? throw new InvalidOperationException(
                $"Entity '{typeof(TEntity).Name}' is not part of the EF Core model.");
        var key = entityType.FindPrimaryKey()
            ?? throw new InvalidOperationException(
                $"Entity '{typeof(TEntity).Name}' does not have a primary key.");
        var keyValues = GetKeyValues(
            entity,
            entry,
            entityType,
            key);
        var existing = await DbSet.FindAsync(keyValues, cancellationToken)
            ?? throw UpdateBatch.MissingEntity<TEntity>();
        return DbContext.Entry(existing);
    }

    private void ApplyUpdate(
        TEntity entity,
        EntityEntry<TEntity> target)
    {
        if (ReferenceEquals(target.Entity, entity))
        {
            DbContext.ChangeTracker.DetectChanges();
            return;
        }

        target.CurrentValues.SetValues(entity);
    }

    private static object?[] GetKeyValues(
        TEntity entity,
        EntityEntry<TEntity> entry,
        Microsoft.EntityFrameworkCore.Metadata.IEntityType entityType,
        Microsoft.EntityFrameworkCore.Metadata.IKey key) =>
        key.Properties
            .Select(property =>
            {
                if (property.PropertyInfo is not null)
                {
                    return property.PropertyInfo.GetValue(entity);
                }

                if (!property.IsShadowProperty())
                {
                    throw new InvalidOperationException(
                        $"Key property '{property.Name}' on '{entityType.ClrType.Name}' " +
                        "does not have a readable CLR property.");
                }

                return entry.Property(property.Name).CurrentValue
                    ?? throw new InvalidOperationException(
                        $"Shadow key property '{property.Name}' on '{entityType.ClrType.Name}' " +
                        "does not have a value.");
            })
            .ToArray();

    private static bool IsDefaultValue(Type type, object? value) =>
        value is null ||
        value.Equals(type.IsValueType ? Activator.CreateInstance(type) : null);

    private sealed record MutationSnapshot(
        EntityEntry Entry,
        EntityState State,
        PropertyValues OriginalValues,
        PropertyValues CurrentValues);

    private static void ValidateBatch(
        TEntity[] entities,
        string parameterName,
        string methodName)
    {
        ArgumentNullException.ThrowIfNull(entities, parameterName);
        if (entities.Length == 0)
        {
            throw new ArgumentException(
                $"{methodName} requires at least one entity.",
                parameterName);
        }

        if (entities.Any(entity => entity is null))
        {
            throw new ArgumentException(
                $"{methodName} cannot contain null elements.",
                parameterName);
        }
    }
}