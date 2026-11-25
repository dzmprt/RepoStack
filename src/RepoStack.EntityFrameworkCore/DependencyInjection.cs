using Microsoft.Extensions.DependencyInjection;
using Microsoft.EntityFrameworkCore;

namespace RepoStack.EntityFrameworkCore;

/// <summary>
/// Dependency injection.
/// </summary>
public static class DependencyInjection
{
    /// <summary>
    /// Add RepoStack providers, repositories and transaction manager for EntityFrameworkCore:
    /// <see cref="IProvider{}"/> -> <see cref="BaseEntityFrameworkCoreProvider{}"/>;
    /// <see cref="IRepository{}"/> -> <see cref="BaseEntityFrameworkCoreRepository{}"/>;
    /// <see cref="ITransactionManager"/> -> <see cref="EntityFrameworkCoreTransactionManager"/>;
    /// </summary>
    /// <param name="services"><see cref="IServiceProvider"/>.</param>
    /// <param name="startTransactionsBeforeAnyModification">Run transactions by default before any database
    /// modification operation. Start a transaction by default before any database modification operation. The
    /// transaction must be committed via ITransactionManager.</param>
    /// <returns><see cref="IServiceProvider"/></returns>
    public static IServiceCollection AddRepoStackEntityFrameworkCore(this IServiceCollection services, bool startTransactionsBeforeAnyModification = false)
    {
        var options = new EntityFrameworkCoreOptions
        {
            StartTransactionsBeforeAnyModification = startTransactionsBeforeAnyModification
        };

        return services
            .AddSingleton(options)
            .AddTransient(typeof(IProvider<>), typeof(BaseEntityFrameworkCoreProvider<>))
            .AddTransient(typeof(IRepository<>), typeof(BaseEntityFrameworkCoreRepository<>))
            .AddScoped<ITransactionManager, EntityFrameworkCoreTransactionManager>();
    }

    /// <summary>
    /// Adds RepoStack Entity Framework Core services using the registered context type.
    /// </summary>
    public static IServiceCollection AddRepoStackEntityFrameworkCore<TContext>(
        this IServiceCollection services,
        bool startTransactionsBeforeAnyModification = false)
        where TContext : DbContext
    {
        services.AddScoped<DbContext>(provider =>
            provider.GetRequiredService<TContext>());
        return services.AddRepoStackEntityFrameworkCore(
            startTransactionsBeforeAnyModification);
    }
}