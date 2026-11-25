using Microsoft.Extensions.DependencyInjection;
using MongoDB.Driver;

namespace RepoStack.MongoDB;

/// <summary>
/// Registers MongoDB-backed RepoStack services.
/// </summary>
public static class DependencyInjection
{
    /// <summary>
    /// Adds RepoStack MongoDB providers, repositories, and transaction management.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="connectionString">The MongoDB connection string.</param>
    /// <param name="databaseName">The database name.</param>
    /// <param name="configure">Optional collection and transaction configuration.</param>
    /// <returns>The service collection.</returns>
    public static IServiceCollection AddRepoStackMongoDB(
        this IServiceCollection services,
        string connectionString,
        string databaseName,
        Action<MongoDBOptions>? configure = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);

        var client = new MongoClient(connectionString);
        return services.AddRepoStackMongoDB(client, databaseName, configure);
    }

    /// <summary>
    /// Adds RepoStack MongoDB services using an existing client and database name.
    /// </summary>
    public static IServiceCollection AddRepoStackMongoDB(
        this IServiceCollection services,
        IMongoClient client,
        string databaseName,
        Action<MongoDBOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);

        return services
            .AddSingleton(client)
            .AddSingleton(client.GetDatabase(databaseName))
            .AddMongoDbCore(configure);
    }

    /// <summary>
    /// Adds RepoStack MongoDB services using an existing database.
    /// </summary>
    public static IServiceCollection AddRepoStackMongoDB(
        this IServiceCollection services,
        IMongoDatabase database,
        Action<MongoDBOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(database);

        return services
            .AddSingleton(database.Client)
            .AddSingleton(database)
            .AddMongoDbCore(configure);
    }

    private static IServiceCollection AddMongoDbCore(
        this IServiceCollection services,
        Action<MongoDBOptions>? configure)
    {
        var options = new MongoDBOptions();
        configure?.Invoke(options);

        return services
            .AddSingleton(options)
            .AddScoped<MongoDBTransactionManager>()
            .AddScoped<ITransactionManager>(provider =>
                provider.GetRequiredService<MongoDBTransactionManager>())
            .AddTransient(typeof(IProvider<>), typeof(BaseMongoDBProvider<>))
            .AddTransient(typeof(IRepository<>), typeof(BaseMongoDBRepository<>));
    }
}
