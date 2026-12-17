using System.Data;
using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Query;
using Microsoft.EntityFrameworkCore.Storage;

namespace RepoStack.EntityFrameworkCore;

/// <summary>
/// Tracks entities and executes writes through a shared EF Core context.
/// </summary>
/// <typeparam name="TEntity">
/// The mapped entity type.
/// </typeparam>
/// <param name="dbContext">
/// The context shared by providers, repositories and the transaction manager in this scope.
/// </param>
/// <param name="transactionManager">
/// The transaction manager for this context.
/// </param>
/// <param name="options">
/// The transaction startup policy. Automatic startup is disabled by default.
/// </param>
public class EntityFrameworkCoreRepository<TEntity>(
    DbContext dbContext, ITransactionManager transactionManager, RepoStackOptions? options = null)
    : EntityFrameworkCoreProvider<TEntity>(dbContext, false), IRepository<TEntity> where TEntity : class
{
    /// <summary>
    /// Inserts a new root entity and rejects implicit inserts of related entities.
    /// </summary>
    /// <inheritdoc/>
    public virtual ValueTask AddAsync(TEntity entity, CancellationToken cancellationToken)
    {
        return InsertAsync([entity], true, cancellationToken);
    }

    /// <inheritdoc/>
    public virtual async ValueTask<bool> AddAsync(TEntity entity, Expression<Func<IQueryable<TEntity>, bool>> condition,
        CancellationToken cancellationToken)
    {
        TEntity[] entities = [entity];
        var count = await RunStateChangeAsync(entities, async () =>
        {
            ArgumentNullException.ThrowIfNull(entity);
            ArgumentNullException.ThrowIfNull(condition);
            ValidateInsert(entities);

            var transaction = DbContext.Database.CurrentTransaction;
            if (transaction is not null && transaction.GetDbTransaction().IsolationLevel != IsolationLevel.Serializable)
            {
                throw new InvalidOperationException("Conditional inserts require a serializable transaction.");
            }

            // Lock the selection before evaluating the condition, including for an empty table.
            var local = transaction is null && options?.StartTransactionsBeforeAnyModification != true;
            transaction ??= await DbContext.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
            await using var owned = local ? transaction : null;
            var allowed = await CheckInsertConditionAsync(condition, cancellationToken);
            var written = allowed ? await SaveInsertAsync(entities, cancellationToken) : 0;
            if (owned is not null)
            {
                await owned.CommitAsync(cancellationToken);
            }
            return (written, entities);
        }, cancellationToken);
        return count != 0;
    }

    private ValueTask<bool> CheckInsertConditionAsync(Expression<Func<IQueryable<TEntity>, bool>> condition,
        CancellationToken cancellationToken)
    {
        var rows = Source;
        var body = ReplacingExpressionVisitor.Replace(condition.Parameters[0], rows.Expression, condition.Body);
        if (body is MethodCallExpression call && call.Method.DeclaringType == typeof(Queryable) &&
            call.Method.Name is nameof(Queryable.All) or nameof(Queryable.Any))
        {
            return new ValueTask<bool>(((IAsyncQueryProvider)rows.Provider).ExecuteAsync<Task<bool>>(body, cancellationToken));
        }

        // A single projection keeps compound conditions such as !Any() && Count() < n in SQL,
        // even when the source table is empty.
        var predicate = Expression.Lambda<Func<int, bool>>(body, Expression.Parameter(typeof(int)));
        return new ValueTask<bool>(rows.Select(_ => 1).Take(1).DefaultIfEmpty()
            .Select(predicate).SingleAsync(cancellationToken));
    }

    /// <summary>
    /// Validates and inserts the supplied roots in a single save operation.
    /// </summary>
    /// <inheritdoc/>
    public virtual ValueTask AddManyAsync(TEntity[] entities, CancellationToken cancellationToken)
    {
        return InsertAsync(entities, false, cancellationToken);
    }

    private async ValueTask InsertAsync(TEntity[] entities, bool single, CancellationToken cancellationToken)
    {
        await RunStateChangeAsync(entities, async () =>
        {
            if (single)
            {
                ArgumentNullException.ThrowIfNull(entities[0], "entity");
            }

            ValidateInsert(entities);
            return (await SaveInsertAsync(entities, cancellationToken), entities);
        }, cancellationToken);
    }

    private void ValidateInsert(TEntity[] entities)
    {
        ValidateBatch(entities);
        foreach (var entity in entities)
        {
            if (IsProviderResult(entity) || DbContext.Entry(entity).State != EntityState.Detached)
            {
                throw new InvalidOperationException("Only new entities can be inserted.");
            }
        }
    }

    private ValueTask<int> SaveInsertAsync(TEntity[] entities, CancellationToken cancellationToken)
    {
        DbSet.AddRange(entities);
        EnsureNoImplicitInserts(new HashSet<object>(entities, ReferenceEqualityComparer.Instance));
        return SaveAsync(cancellationToken);
    }

    /// <summary>
    /// Deletes the only entity matching the required predicate.
    /// </summary>
    /// <inheritdoc/>
    public virtual ValueTask<int> DeleteAsync(IQuery<TEntity> query, CancellationToken cancellationToken)
    {
        return RunStateChangeAsync([], () =>
        {
            ArgumentNullException.ThrowIfNull(query);
            var predicate = query.Predicate ?? throw new ArgumentException("A filter is required.", nameof(query));
            return DeleteOneAsync(predicate, cancellationToken);
        }, cancellationToken);
    }

    /// <summary>
    /// Deletes the only entity matching the required predicate.
    /// </summary>
    /// <inheritdoc/>
    public virtual ValueTask<int> DeleteAsync(Expression<Func<TEntity, bool>> predicate, CancellationToken cancellationToken)
    {
        return RunStateChangeAsync([], () => DeleteOneAsync(predicate, cancellationToken), cancellationToken);
    }

    private async ValueTask<(int Count, TEntity[] Entities)> DeleteOneAsync(
        Expression<Func<TEntity, bool>> predicate, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(predicate);
        var entity = await Source.SingleAsync(predicate, cancellationToken);
        DbSet.Remove(entity);
        EnsureNoImplicitInserts();
        await SaveAsync(cancellationToken);
        return (1, [entity]);
    }

    /// <summary>
    /// Deletes the selected rows and detaches matching tracked entities.
    /// </summary>
    /// <inheritdoc/>
    public virtual ValueTask<int> DeleteManyAsync(IQuery<TEntity> query, CancellationToken cancellationToken)
    {
        return RunStateChangeAsync([], () =>
        {
            ArgumentNullException.ThrowIfNull(query);
            // Validate custom query implementations and execute the same selection we checked.
            var selection = new Query<TEntity>(query.Predicate, query.Orderings, query.Limit, query.Offset);
            if (selection.Predicate is null && selection.Limit is null && selection.Offset.GetValueOrDefault() == 0)
            {
                throw new ArgumentException("Use DeleteAllAsync for an unfiltered deletion.", nameof(query));
            }

            return DeleteRowsAsync(BuildQuery(selection), cancellationToken);
        }, cancellationToken);
    }

    /// <summary>
    /// Deletes the selected rows and detaches matching tracked entities.
    /// </summary>
    /// <inheritdoc/>
    public virtual ValueTask<int> DeleteManyAsync(Expression<Func<TEntity, bool>> predicate, CancellationToken cancellationToken)
    {
        return RunStateChangeAsync([], () => DeleteRowsAsync(Source.Where(predicate), cancellationToken), cancellationToken);
    }

    /// <summary>
    /// Deletes every entity visible through the current query filters.
    /// </summary>
    /// <inheritdoc/>
    public virtual ValueTask<int> DeleteAllAsync(CancellationToken cancellationToken)
    {
        return RunStateChangeAsync([], () => DeleteRowsAsync(Source, cancellationToken), cancellationToken);
    }

    private async ValueTask<(int Count, TEntity[] Entities)> DeleteRowsAsync(
        IQueryable<TEntity> rows, CancellationToken cancellationToken)
    {
        await BeginTransactionIfNotStartedAsync(cancellationToken);
        // Only the base repository is guaranteed to have no-op hooks.
        if (GetType() == typeof(EntityFrameworkCoreRepository<TEntity>) && !DbContext.ChangeTracker.Entries<TEntity>().Any())
        {
            return (await rows.ExecuteDeleteAsync(cancellationToken), []);
        }

        var entities = await rows.ToArrayAsync(cancellationToken);
        if (entities.Length > 0)
        {
            DbSet.RemoveRange(entities);
            EnsureNoImplicitInserts();
            await DbContext.SaveChangesAsync(cancellationToken);
        }

        return (entities.Length, entities);
    }

    /// <summary>
    /// Writes all updatable properties of a tracked entity, including unchanged values.
    /// </summary>
    /// <inheritdoc/>
    public virtual ValueTask<int> UpdateAsync(TEntity entity, CancellationToken cancellationToken)
    {
        TEntity[] entities = [entity];
        return RunStateChangeAsync(entities, async () =>
        {
            var entry = RequireTracked(entity);
            EnsureNoImplicitInserts();
            entry.State = EntityState.Modified;
            return (await SaveAsync(cancellationToken), entities);
        }, cancellationToken);
    }

    /// <summary>
    /// Validates the batch and writes all updatable properties of each tracked entity.
    /// </summary>
    /// <inheritdoc/>
    public virtual ValueTask<int> UpdateManyAsync(TEntity[] entities, CancellationToken cancellationToken)
    {
        return RunStateChangeAsync(entities, async () =>
        {
            ValidateBatch(entities);
            var entries = entities.Select(RequireTracked).ToArray();
            EnsureNoImplicitInserts();
            foreach (var entry in entries)
            {
                entry.State = EntityState.Modified;
            }

            return (await SaveAsync(cancellationToken), entities);
        }, cancellationToken);
    }

    /// <summary>
    /// Writes all updatable properties when the stored row satisfies the optimistic lock condition.
    /// </summary>
    /// <inheritdoc/>
    public virtual ValueTask<int> UpdateAsync(TEntity entity,
        Expression<Func<TEntity, bool>> optimisticLockCondition, CancellationToken cancellationToken)
    {
        TEntity[] entities = [entity];
        return RunStateChangeAsync(entities, async () =>
        {
            ArgumentNullException.ThrowIfNull(optimisticLockCondition);
            var entry = RequireTracked(entity);
            var entries = ConditionalUpdate<TEntity>.GetEntries(entry, TrackedEntries());
            entry.State = EntityState.Modified;
            var count = await UpdateIfMatchesAsync(entries, optimisticLockCondition, cancellationToken);
            return (count, entities);
        }, cancellationToken);
    }

    private async ValueTask<int> UpdateIfMatchesAsync(List<EntityEntry> entries,
        Expression<Func<TEntity, bool>> optimisticLockCondition, CancellationToken cancellationToken)
    {
        await BeginTransactionIfNotStartedAsync(cancellationToken);
        var rowsChanged = await ConditionalUpdate<TEntity>.ExecuteAsync(
            Source, entries, optimisticLockCondition, cancellationToken);

        if (rowsChanged == 0)
        {
            throw new OptimisticLockException<TEntity>();
        }

        foreach (var entry in entries)
        {
            // EF Core 10 exposes full snapshot acceptance only for the entire tracker publicly.
            // Accept just the written entries, including their optional complex object snapshots.
#pragma warning disable EF1001
            entry.GetInfrastructure().AcceptChanges();
#pragma warning restore EF1001
        }
        return rowsChanged;
    }

    private EntityEntry<TEntity> RequireTracked(TEntity entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        var entry = DbContext.Entry(entity);
        if (IsProviderResult(entity) || !entry.IsKeySet || entry.State is not (EntityState.Modified or EntityState.Unchanged))
        {
            throw new InvalidOperationException("Load the entity through a repository in this context before updating it.");
        }

        return entry;
    }

    private sealed class KeyComparer : IEqualityComparer<object?[]>
    {
        public bool Equals(object?[]? x, object?[]? y)
        {
            return System.Collections.StructuralComparisons.StructuralEqualityComparer.Equals(x, y);
        }

        public int GetHashCode(object?[] obj)
        {
            return System.Collections.StructuralComparisons.StructuralEqualityComparer.GetHashCode(obj);
        }
    }

    private void ValidateBatch(TEntity[] entities)
    {
        ArgumentNullException.ThrowIfNull(entities);
        if (entities.Length == 0 || entities.Any(entity => entity is null))
        {
            throw new ArgumentException("A nonempty batch without null elements is required.", nameof(entities));
        }

        var instances = new HashSet<TEntity>(ReferenceEqualityComparer.Instance);
        var keys = new HashSet<object?[]>(new KeyComparer());
        foreach (var entity in entities)
        {
            var entry = DbContext.Entry(entity);
            if (!instances.Add(entity) ||
            (entry.IsKeySet &&
            !keys.Add([.. entry.Metadata
                .FindPrimaryKey()!
                .Properties.Select(property => entry.Property(property.Name).CurrentValue)])))
            {
                throw new ArgumentException("Duplicate entity or primary key.", nameof(entities));
            }
        }
    }

    private IEnumerable<EntityEntry> TrackedEntries()
    {
        var tracker = DbContext.ChangeTracker;
        if (!tracker.AutoDetectChangesEnabled)
        {
            tracker.DetectChanges();
        }
        return tracker.Entries();
    }

    private void EnsureNoImplicitInserts(HashSet<object>? allowed = null)
    {
        if (TrackedEntries().Any(entry =>
            entry.State == EntityState.Added && !entry.Metadata.IsOwned() && allowed?.Contains(entry.Entity) != true))
        {
            throw new InvalidOperationException("Insert new related entities explicitly before referencing them.");
        }
    }

    private ValueTask<int> RunStateChangeAsync(TEntity[] entities,
        Func<ValueTask<(int Count, TEntity[] Entities)>> operation, CancellationToken cancellationToken)
    {
        return ContextExecution.RunAsync(DbContext, async () =>
        {
            var inputs = Array.AsReadOnly(entities ?? []);
            await OnBeforeStateChangeAsync(inputs, cancellationToken);
            var (count, affected) = await operation();
            var results = ReferenceEquals(entities, affected) ? inputs : Array.AsReadOnly(affected);
            await OnAfterStateChangeAsync(count == 0 ? [] : results, cancellationToken);
            return count;
        });
    }

    private async ValueTask<int> SaveAsync(CancellationToken cancellationToken)
    {
        await BeginTransactionIfNotStartedAsync(cancellationToken);
        return await DbContext.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// Starts a transaction before a write when automatic startup is enabled and no transaction is active.
    /// </summary>
    /// <param name="cancellationToken">
    /// A token that can cancel the operation.
    /// </param>
    /// <returns>
    /// An operation that completes once the context is ready for the write.
    /// </returns>
    protected virtual async ValueTask BeginTransactionIfNotStartedAsync(CancellationToken cancellationToken)
    {
        if (options?.StartTransactionsBeforeAnyModification == true && !transactionManager.IsTransactionStarted)
        {
            await transactionManager.BeginTransactionIfNotExistsAsync(cancellationToken);
        }
    }

    /// <inheritdoc/>
    public virtual ValueTask OnBeforeStateChangeAsync(IReadOnlyList<TEntity> entities, CancellationToken cancellationToken)
    {
        return ValueTask.CompletedTask;
    }

    /// <inheritdoc/>
    public virtual ValueTask OnAfterStateChangeAsync(IReadOnlyList<TEntity> entities, CancellationToken cancellationToken)
    {
        return ValueTask.CompletedTask;
    }
}
