using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace RepoStack.EntityFrameworkCore;

// All repository types, providers and transaction managers share one failure state per context lease.

/// <summary>
/// Guards EF Core operations and shares failure state across repositories using the same context lease.
/// </summary>
internal static class ContextExecution
{
    private sealed record Failure(DbContextId ContextId, Exception Error);

    private static readonly ConditionalWeakTable<DbContext, Failure> _failures = [];

    private static void ThrowIfFailed(DbContext context)
    {
        if (_failures.TryGetValue(context, out var failure) && failure.ContextId == context.ContextId)
        {
            throw new InvalidOperationException("This context failed. Start a new scope before retrying.", failure.Error);
        }
    }

    private static void RejectSaveAfterFailure(object? sender, SavingChangesEventArgs args)
    {
        if (sender is DbContext context)
        {
            ThrowIfFailed(context);
        }
    }

    internal static void MarkFailed(DbContext context, Exception error)
    {
        _failures.AddOrUpdate(context, new Failure(context.ContextId, error));
        context.SavingChanges -= RejectSaveAfterFailure;
        context.SavingChanges += RejectSaveAfterFailure;
    }

    internal static async ValueTask<T> RunAsync<T>(DbContext context, Func<ValueTask<T>> operation)
    {
        ThrowIfFailed(context);
        var tracker = context.ChangeTracker;
        tracker.Tracking += RejectImplicitAttach;
        try
        {
            return await operation();
        }
        catch (Exception error)
        {
            MarkFailed(context, error);
            try
            {
                if (context.Database.CurrentTransaction is { } transaction)
                {
                    await transaction.RollbackAsync(CancellationToken.None);
                }
            }
            catch (Exception rollbackError)
            {
                throw new AggregateException(error, rollbackError);
            }
            finally
            {
                tracker.Clear();
            }
            throw;
        }
        finally
        {
            tracker.Tracking -= RejectImplicitAttach;
        }
    }

    private static void RejectImplicitAttach(object? sender, EntityTrackingEventArgs args)
    {
        // DetectChanges can silently attach an existing key from a detached navigation.
        if (!args.FromQuery && args.State != EntityState.Added)
        {
            throw new InvalidOperationException("Load related entities through a repository in this context.");
        }
    }

    internal static async ValueTask RunAsync(DbContext context, Func<ValueTask> operation)
    {
        await RunAsync(context, async () =>
        {
            await operation();
            return true;
        });
    }
}
