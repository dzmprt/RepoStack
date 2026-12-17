using Microsoft.Extensions.DependencyInjection;

namespace RepoStack.EntityFrameworkCore;

/// <summary>
/// Configuration shared by repositories in one service container.
/// </summary>
/// <param name="StartTransactionsBeforeAnyModification">
/// Whether the first write starts a transaction that the caller must commit.
/// </param>
public sealed record RepoStackOptions(bool StartTransactionsBeforeAnyModification = false);

/// <summary>
/// Registers RepoStack services for an EF Core context.
/// </summary>
public static class DependencyInjection
{
    /// <summary>
    /// Registers EF Core providers, repositories and a scoped transaction manager.
    /// </summary>
    /// <param name="services">
    /// The service collection containing the scoped <see cref="Microsoft.EntityFrameworkCore.DbContext"/> registration.
    /// </param>
    /// <param name="startTransactionsBeforeAnyModification">
    /// Set to <see langword="true"/> to begin a transaction on the first write in each scope.
    /// </param>
    /// <returns>
    /// The same service collection for further configuration.
    /// </returns>
    public static IServiceCollection AddRepoStackEntityFrameworkCore(this IServiceCollection services,
        bool startTransactionsBeforeAnyModification = false)
    {
        return services
                .AddSingleton(new RepoStackOptions(startTransactionsBeforeAnyModification))
                .AddTransient(typeof(IProvider<>), typeof(EntityFrameworkCoreProvider<>))
                .AddTransient(typeof(IRepository<>), typeof(EntityFrameworkCoreRepository<>))
                .AddScoped<ITransactionManager, TransactionManager>();
    }
}
