using Books.Domain;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RepoStack;
using RepoStack.EntityFrameworkCore;

namespace Books.Infrastructure;

/// <summary>
/// Dependency injection.
/// </summary>
public static class DependencyInjection
{
    /// <summary>
    /// Registers the SQLite context and RepoStack services.
    /// </summary>
    /// <param name="services">
    /// The service collection to configure.
    /// </param>
    /// <returns>
    /// The same service collection for further configuration.
    /// </returns>
    public static IServiceCollection AddPersistenceServices(this IServiceCollection services)
    {
        var connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = $"Books-{Guid.NewGuid():N}",
            Mode = SqliteOpenMode.Memory,
            Cache = SqliteCacheMode.Shared,
            Pooling = false
        }.ToString();

        // Keep the database alive for the host lifetime. Each context opens its own connection.
        return services.AddSingleton(_ =>
            {
                var anchor = new SqliteConnection(connectionString);
                anchor.Open();
                return anchor;
            })
            .AddDbContext<DbContext, ApplicationDbContext>((provider, options) =>
                options.UseSqlite(provider.GetRequiredService<SqliteConnection>().ConnectionString))
            .AddRepoStackEntityFrameworkCore()
            .AddTransient<IRepository<Author>, CustomEntityFrameworkCoreRepository<Author>>()
            .AddTransient<IRepository<Genre>, CustomEntityFrameworkCoreRepository<Genre>>()
            .AddTransient<IRepository<Book>, BookRepository>();
    }
}
