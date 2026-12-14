using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata;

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
        : base(dbContext)
    {
        ArgumentNullException.ThrowIfNull(transactionManager);
        this.transactionManager = transactionManager;
        this.options = options ?? new EntityFrameworkCoreOptions();
    }

    public virtual async ValueTask AddAsync(TEntity entity, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entity);
        await ExecuteMutationAsync(cancellationToken, async mutation =>
        {
            mutation.BeginWrite();
            DbSet.Add(entity);
            return await DbContext.SaveChangesAsync(cancellationToken);
        }, [entity], requireTransaction: false);
    }

    public virtual async ValueTask AddManyAsync(TEntity[] entities, CancellationToken cancellationToken)
    {
        MutationTransaction.ValidateBatch(entities, nameof(entities), "AddManyAsync");
        await ExecuteMutationAsync(cancellationToken, async mutation =>
        {
            mutation.BeginWrite();
            DbSet.AddRange(entities);
            return await DbContext.SaveChangesAsync(cancellationToken);
        }, entities);
    }

    public virtual ValueTask<int> DeleteAsync(
        Expression<Func<TEntity, bool>>? predicate,
        CancellationToken cancellationToken) =>
        DeleteAsync(new Query<TEntity>(predicate), cancellationToken);

    public virtual async ValueTask<int> DeleteAsync(IQuery<TEntity> specification, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(specification);
        return await ExecuteMutationAsync(cancellationToken, async mutation =>
        {
            var row = await WithKeys(CreateQueryWithoutPagination(specification)).SingleAsync(cancellationToken);
            mutation.BeginWrite();
            Remove(row);
            try
            {
                await DbContext.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateConcurrencyException error) when (
                error.Entries.Any(entry => entry.Entity is TEntity && entry.State == EntityState.Deleted))
            {
                throw new InvalidOperationException("The selected entity changed or was deleted.", error);
            }
            return 1;
        });
    }

    public virtual ValueTask<int> DeleteManyAsync(
        Expression<Func<TEntity, bool>>? predicate,
        CancellationToken cancellationToken) =>
        DeleteManyAsync(new Query<TEntity>(predicate), cancellationToken);

    public virtual async ValueTask<int> DeleteManyAsync(IQuery<TEntity> specification, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(specification);
        if (specification.Orderings.Count == 0 &&
            !specification.Limit.HasValue &&
            !specification.Offset.HasValue)
        {
            return await ExecuteMutationAsync(cancellationToken, async mutation =>
            {
                var query = CreateQueryByQuery(specification);
                var local = DbSet.Local;
                var matchingKeys = local.Count > 0
                    ? await query.Select(KeySelector()).ToArrayAsync(cancellationToken)
                    : [];
                mutation.BeginWrite();
                var affected = await query.ExecuteDeleteAsync(cancellationToken);
                foreach (var key in matchingKeys)
                {
                    if (local.FindEntryUntyped(key) is { } entry)
                    {
                        entry.State = EntityState.Detached;
                    }
                }

                return affected;
            });
        }

        return await ExecuteMutationAsync(cancellationToken, async mutation =>
        {
            var rows = await WithKeys(CreateQueryByQuery(specification)).ToArrayAsync(cancellationToken);
            mutation.BeginWrite();
            foreach (var row in rows)
            {
                Remove(row);
            }

            await DbContext.SaveChangesAsync(cancellationToken);
            return rows.Length;
        });
    }

    public virtual async ValueTask<int> UpdateAsync(TEntity entity, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entity);
        return await SaveEntitiesAsync([entity], upsert: false, batch: false, cancellationToken);
    }

    public virtual async ValueTask<int> UpdateManyAsync(TEntity[] entities, CancellationToken cancellationToken)
    {
        MutationTransaction.ValidateBatch(entities, nameof(entities), "UpdateManyAsync");
        return await SaveEntitiesAsync(entities, upsert: false, batch: true, cancellationToken);
    }

    public virtual async ValueTask<int> UpsertAsync(TEntity entity, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entity);
        return await SaveEntitiesAsync([entity], upsert: true, batch: false, cancellationToken);
    }

    public virtual async ValueTask<int> UpsertManyAsync(TEntity[] entities, CancellationToken cancellationToken)
    {
        MutationTransaction.ValidateBatch(entities, nameof(entities), "UpsertManyAsync");
        return await SaveEntitiesAsync(entities, upsert: true, batch: true, cancellationToken);
    }

    // Detached entities do not carry shadow keys. Read the full key in the same query.
    private Expression<Func<TEntity, object?[]>> KeySelector()
    {
        var key = DbSet.EntityType.FindPrimaryKey()
            ?? throw new InvalidOperationException($"Entity '{typeof(TEntity).Name}' does not have a primary key.");
        var row = Expression.Parameter(typeof(TEntity), "row");
        var values = key.Properties.Select(property => Expression.Call(
            typeof(EF), nameof(EF.Property), [typeof(object)], row, Expression.Constant(property.Name)));
        return Expression.Lambda<Func<TEntity, object?[]>>(Expression.NewArrayInit(typeof(object), values), row);
    }

    private sealed record DeleteRow(TEntity Entity, object?[] Key);

    private IQueryable<DeleteRow> WithKeys(IQueryable<TEntity> query)
    {
        var selector = KeySelector();
        var row = selector.Parameters[0];
        var result = Expression.New(typeof(DeleteRow).GetConstructors().Single(), row, selector.Body);
        return query.Select(Expression.Lambda<Func<TEntity, DeleteRow>>(result, row));
    }

    private void Remove(DeleteRow row)
    {
        var target = DbSet.Local.FindEntryUntyped(row.Key) ?? DbContext.Entry(row.Entity);
        if (target.State == EntityState.Detached)
        {
            SetShadowKeys(target, target.Metadata.FindPrimaryKey()!, row.Key);
        }

        target.State = EntityState.Deleted;
    }

    private static void SetShadowKeys(EntityEntry<TEntity> target, IKey key, object?[] values)
    {
        for (var index = 0; index < key.Properties.Count; index++)
        {
            var property = key.Properties[index];
            if (property.IsShadowProperty())
            {
                target.Property(property.Name).CurrentValue = values[index];
            }
        }
    }

    // Preload common scalar keys in bounded queries. Keep the existing per-key path for
    // shadow/composite keys and custom converters.
    private async Task<bool> PreloadAsync(TEntity[] entities, bool upsert, CancellationToken token)
    {
        var key = DbSet.EntityType.FindPrimaryKey()
            ?? throw new InvalidOperationException("Batch writes require a primary key.");
        var keys = entities.Select(entity => GetKeyValues(entity, DbContext.Entry(entity), DbSet.EntityType, key))
            .Where(values => !upsert || !key.Properties.Zip(values).Any(pair =>
                pair.First.ValueGenerated != ValueGenerated.Never && IsDefaultValue(pair.First.ClrType, pair.Second)))
            .ToArray();
        MutationTransaction.RequireUniqueKeys(keys);

        if (key.Properties.Count != 1 || key.Properties[0].PropertyInfo is not { } member ||
            key.Properties[0].GetValueConverter() is not null ||
            !(member.PropertyType == typeof(int) || member.PropertyType == typeof(long) || member.PropertyType == typeof(Guid)))
            return false;

        var row = Expression.Parameter(typeof(TEntity), "row");
        foreach (var chunk in keys.Chunk(500))
        {
            var ids = Array.CreateInstance(member.PropertyType, chunk.Length);
            for (var index = 0; index < chunk.Length; index++)
                ids.SetValue(chunk[index][0], index);
            var contains = Expression.Call(typeof(Enumerable), nameof(Enumerable.Contains), [member.PropertyType],
                Expression.Constant(ids), Expression.Property(row, member));
            var predicate = Expression.Lambda<Func<TEntity, bool>>(contains, row);
            var existing = await CreateSource().Where(predicate).ToArrayAsync(token);
            if (!upsert && existing.Length != chunk.Length)
                throw MutationTransaction.MissingEntity<TEntity>();

            foreach (var entity in existing)
            {
                if (DbSet.Local.FindEntryUntyped([member.GetValue(entity)]) is null)
                    DbContext.Entry(entity).State = EntityState.Unchanged;
            }
        }

        return true;
    }

    private ValueTask<int> SaveEntitiesAsync(
        TEntity[] entities, bool upsert, bool batch, CancellationToken cancellationToken) =>
        ExecuteMutationAsync(cancellationToken, async mutation =>
        {
            // CaptureMutationState already ran detection. Re-scanning the whole tracker on
            // each Local/Entry access makes large batches quadratic.
            using var pause = new DetectionPause(DbContext.ChangeTracker);
            var previouslyTracked = upsert ? null : DbSet.Local.ToHashSet(ReferenceEqualityComparer.Instance);
            var preloaded = batch && entities.Length > 1 && await PreloadAsync(entities, upsert, cancellationToken);
            var targets = new EntityEntry<TEntity>[entities.Length];
            for (var index = 0; index < entities.Length; index++)
            {
                if (upsert)
                {
                    targets[index] = await PrepareUpsertAsync(entities[index], preloaded, cancellationToken);
                    continue;
                }

                var target = await ResolveUpdateTargetAsync(entities[index], cancellationToken);
                if (!preloaded && previouslyTracked!.Contains(target.Entity) &&
                    await target.GetDatabaseValuesAsync(cancellationToken) is null)
                {
                    throw MutationTransaction.MissingEntity<TEntity>();
                }

                targets[index] = target;
            }

            if (!upsert)
            {
                for (var index = 0; index < entities.Length; index++)
                {
                    ApplyUpdate(entities[index], targets[index]);
                }
            }

            pause.Resume();
            // SaveChanges also flushes unrelated tracked entities. Count only the requested targets.
            DbContext.ChangeTracker.DetectChanges();
            var changed = targets
                .Where(entry => entry.State is EntityState.Added or EntityState.Modified)
                .Select(entry => entry.Entity)
                .Distinct(ReferenceEqualityComparer.Instance)
                .Count();
            mutation.BeginWrite();
            await DbContext.SaveChangesAsync(cancellationToken);
            for (var index = 0; index < targets.Length; index++)
            {
                foreach (var token in targets[index].Properties.Where(p =>
                             p.Metadata.IsConcurrencyToken && p.Metadata.ValueGenerated != ValueGenerated.Never))
                {
                    if (token.Metadata.PropertyInfo is { CanWrite: true } property)
                    {
                        property.SetValue(entities[index], token.CurrentValue);
                    }
                }
            }
            return changed;
        }, entities, requireTransaction: batch);

    private async ValueTask<int> ExecuteMutationAsync(
        CancellationToken cancellationToken,
        Func<MutationTransaction, ValueTask<int>> operation,
        IReadOnlyCollection<TEntity>? entities = null,
        bool requireTransaction = true)
    {
        using var lease = await MutationTransaction.EnterAsync(DbContext, cancellationToken);
        var hadTransaction = transactionManager.IsTransactionStarted;
        async Task<int> ExecuteAttemptAsync()
        {
            var snapshot = CaptureMutationState();
            try
            {
                var result = await MutationTransaction.ExecuteAsync(transactionManager,
                    options.StartTransactionsBeforeAnyModification, requireTransaction, operation, cancellationToken, alreadyEntered: true);
                DetachNewEntries(snapshot);
                return result;
            }
            catch
            {
                if (!hadTransaction || transactionManager.IsTransactionStarted)
                {
                    RestoreMutationState(snapshot, entities ?? []);
                }

                throw;
            }
        }

        if (!requireTransaction || hadTransaction || options.StartTransactionsBeforeAnyModification)
        {
            return await ExecuteAttemptAsync();
        }

        // A retry must replay the entire standalone transaction, including reads and commit.
        return await DbContext.Database.CreateExecutionStrategy().ExecuteAsync(
            _ => ExecuteAttemptAsync(), cancellationToken);
    }

    private sealed class DetectionPause(ChangeTracker tracker) : IDisposable
    {
        private readonly bool enabled = Pause(tracker);

        private static bool Pause(ChangeTracker tracker)
        {
            var previous = tracker.AutoDetectChangesEnabled;
            tracker.AutoDetectChangesEnabled = false;
            return previous;
        }

        public void Resume() => tracker.AutoDetectChangesEnabled = enabled;
        public void Dispose() => Resume();
    }

    private MutationSnapshot[] CaptureMutationState()
    {
        if (!DbContext.ChangeTracker.AutoDetectChangesEnabled)
            DbContext.ChangeTracker.DetectChanges();
        return DbContext.ChangeTracker.Entries()
            .Select(entry => new MutationSnapshot(
                entry.Entity,
                entry.State,
                entry.State == EntityState.Unchanged ? null : entry.OriginalValues.Clone(),
                entry.CurrentValues.Clone()))
            .ToArray();
    }

    private void DetachNewEntries(MutationSnapshot[] snapshot)
    {
        using var pause = new DetectionPause(DbContext.ChangeTracker);
        var previousEntities = snapshot
            .Select(item => item.Entity)
            .ToHashSet(ReferenceEqualityComparer.Instance);
        foreach (var entry in DbContext.ChangeTracker.Entries().ToArray())
        {
            if (!previousEntities.Contains(entry.Entity))
            {
                entry.State = EntityState.Detached;
            }
        }
    }

    private void RestoreMutationState(
        MutationSnapshot[] snapshot,
        IReadOnlyCollection<TEntity> mutationEntities)
    {
        DetachNewEntries(snapshot);
        var mutatedEntities = mutationEntities
            .ToHashSet(ReferenceEqualityComparer.Instance);
        foreach (var item in snapshot)
        {
            // Rolling back an owned transaction clears the tracker, invalidating the old entries.
            var entry = DbContext.Entry(item.Entity);
            entry.State = item.State;
            entry.OriginalValues.SetValues(item.OriginalValues ?? item.CurrentValues);
            entry.CurrentValues.SetValues(item.CurrentValues);
            entry.State = mutatedEntities.Contains(item.Entity) && item.State == EntityState.Modified
                ? EntityState.Detached
                : item.State;
        }
    }

    private async ValueTask<EntityEntry<TEntity>> PrepareUpsertAsync(
        TEntity entity,
        bool preloaded,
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
            .Any(item => item.First.ValueGenerated != ValueGenerated.Never &&
                         IsDefaultValue(item.First.ClrType, item.Second));

        if (hasUnsetGeneratedKey || (preloaded && DbSet.Local.FindEntryUntyped(keyValues) is null))
        {
            return DbSet.Add(entity);
        }

        var target = await FindWriteTargetAsync(key, keyValues, cancellationToken);
        if (target is null)
        {
            return DbSet.Add(entity);
        }

        ApplyUpdate(entity, target);
        return target;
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
        return await FindWriteTargetAsync(key, keyValues, cancellationToken)
            ?? throw MutationTransaction.MissingEntity<TEntity>();
    }

    private async ValueTask<EntityEntry<TEntity>?> FindWriteTargetAsync(
        IKey key, object?[] keyValues, CancellationToken cancellationToken)
    {
        if (DbSet.Local.FindEntryUntyped(keyValues) is { } local)
        {
            return local;
        }

        var query = CreateSource();
        for (var index = 0; index < key.Properties.Count; index++)
        {
            var name = key.Properties[index].Name;
            var value = keyValues[index];
            query = query.Where(row => object.Equals(EF.Property<object>(row, name), value));
        }

        var existing = await query.SingleOrDefaultAsync(cancellationToken);
        if (existing is null)
        {
            return null;
        }

        // Attach only the write target, without walking its navigation properties.
        var target = DbContext.Entry(existing);
        SetShadowKeys(target, key, keyValues);
        target.State = EntityState.Unchanged;
        return target;
    }

    private static void ApplyUpdate(TEntity entity, EntityEntry<TEntity> target)
    {
        if (!ReferenceEquals(target.Entity, entity))
        {
            foreach (var token in target.Properties.Where(p => p.Metadata.IsConcurrencyToken))
            {
                if (token.Metadata.PropertyInfo is not { } property)
                {
                    throw new NotSupportedException($"Detached writes require a readable concurrency token '{token.Metadata.Name}'.");
                }

                // The caller's version is the precondition, even when reloading the target just now.
                token.OriginalValue = property.GetValue(entity);
            }
            target.CurrentValues.SetValues(entity);
        }
    }

    private static object?[] GetKeyValues(
        TEntity entity,
        EntityEntry<TEntity> entry,
        IEntityType entityType,
        IKey key) =>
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
        object Entity,
        EntityState State,
        PropertyValues? OriginalValues,
        PropertyValues CurrentValues);
}
