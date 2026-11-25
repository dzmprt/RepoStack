using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace RepoStack.PostgreSQL;

/// <summary>
/// Registers Npgsql-backed RepoStack services.
/// </summary>
public static class DependencyInjection
{
    /// <summary>
    /// Adds RepoStack PostgreSQL providers, repositories, and transaction management.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="connectionString">The PostgreSQL connection string.</param>
    /// <param name="configure">Optional mapping and transaction configuration.</param>
    /// <returns>The service collection.</returns>
    public static IServiceCollection AddRepoStackPostgreSQL(
        this IServiceCollection services,
        string connectionString,
        Action<PostgreSqlOptions>? configure = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);

        var options = new PostgreSqlOptions();
        configure?.Invoke(options);
        return services
            .AddSingleton(options)
            .AddSingleton(_ => NpgsqlDataSource.Create(connectionString))
            .AddPostgreSqlCore();
    }

    /// <summary>
    /// Adds RepoStack PostgreSQL services using an existing Npgsql data source.
    /// </summary>
    public static IServiceCollection AddRepoStackPostgreSQL(
        this IServiceCollection services,
        NpgsqlDataSource dataSource,
        Action<PostgreSqlOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(dataSource);

        var options = new PostgreSqlOptions();
        configure?.Invoke(options);
        return services
            .AddSingleton(options)
            .AddSingleton(dataSource)
            .AddPostgreSqlCore();
    }

    private static IServiceCollection AddPostgreSqlCore(this IServiceCollection services) =>
        services
            .AddScoped<PostgreSqlSession>()
            .AddTransient(typeof(IProvider<>), typeof(BasePostgreSQLProvider<>))
            .AddTransient(typeof(IRepository<>), typeof(BasePostgreSQLRepository<>))
            .AddScoped<ITransactionManager, PostgreSQLTransactionManager>();
}
