using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RepoStack.EntityFrameworkCore;

namespace Books.Infrastructure;

/// <summary>
/// Dependency injection.
/// </summary>
public static class DependencyInjection
{
    /// <summary>
    /// Add application services.
    /// </summary>
    /// <param name="services"><see cref="IServiceProvider"/>.</param>
    /// <returns><see cref="IServiceProvider"/></returns>
    public static IServiceCollection AddPersistenceServices(this IServiceCollection services)
    {
        return services
            .AddSingleton(_ =>
            {
                var connectionString = new SqliteConnectionStringBuilder
                {
                    DataSource = $"RepoStackBooks-{Guid.NewGuid():N}",
                    Mode = SqliteOpenMode.Memory,
                    Cache = SqliteCacheMode.Shared,
                    Pooling = false
                }.ToString();
                var keeperConnection = new SqliteConnection(connectionString);
                keeperConnection.Open();
                return keeperConnection;
            })
            .AddDbContext<DbContext, ApplicationDbContext>((provider, options) =>
                options.UseSqlite(provider.GetRequiredService<SqliteConnection>().ConnectionString))
            .AddRepoStackEntityFrameworkCore(true);
    }
}