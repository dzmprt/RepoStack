using Microsoft.Extensions.DependencyInjection;

namespace RepoStack.SqlServer;

/// <summary>
/// Registers Microsoft.Data.SqlClient-backed RepoStack services.
/// </summary>
public static class DependencyInjection
{
    public static IServiceCollection AddRepoStackSqlServer(
        this IServiceCollection services,
        string connectionString,
        Action<SqlServerOptions>? configure = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);

        var options = new SqlServerOptions();
        configure?.Invoke(options);
        return services
            .AddSingleton(options)
            .AddScoped(_ => new SqlServerSession(connectionString))
            .AddScoped<ITransactionManager, SqlServerTransactionManager>()
            .AddTransient(typeof(IProvider<>), typeof(BaseSqlServerProvider<>))
            .AddTransient(typeof(IRepository<>), typeof(BaseSqlServerRepository<>));
    }
}
