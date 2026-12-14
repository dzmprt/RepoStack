using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MongoDB.Driver;
using Npgsql;
using RepoStack;
using RepoStack.EntityFrameworkCore;
using RepoStack.MongoDB;
using RepoStack.PostgreSQL;
using RepoStack.SqlServer;
using TestAll.Web.Models;

namespace TestAll.Web.Data;

public static class BackendRegistration
{
    public static IServiceCollection AddTestAllBackends(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddKeyedScoped<IProvider<Book>>(BackendKeys.EntityFrameworkCore, (provider, _) =>
            new BaseEntityFrameworkCoreProvider<Book>(
                provider.GetRequiredService<LibraryDbContext>()));
        services.AddKeyedScoped<ITransactionManager>(BackendKeys.EntityFrameworkCore, (provider, key) =>
            new EntityFrameworkCoreTransactionManager(provider.GetRequiredService<LibraryDbContext>()));
        services.AddKeyedScoped<IRepository<Book>>(BackendKeys.EntityFrameworkCore, (provider, key) =>
            new BaseEntityFrameworkCoreRepository<Book>(
                provider.GetRequiredService<LibraryDbContext>(),
                provider.GetRequiredKeyedService<ITransactionManager>(key)));

        services.AddKeyedSingleton("postgresql-data-source", (_, _) =>
            NpgsqlDataSource.Create(configuration.GetConnectionString("library-postgres")
                ?? throw MissingConnection("library-postgres")));
        services.AddKeyedScoped<PostgreSqlSession>(BackendKeys.PostgreSQL, (provider, _) =>
            new PostgreSqlSession(provider.GetRequiredKeyedService<NpgsqlDataSource>("postgresql-data-source")));
        services.AddKeyedScoped<ITransactionManager>(BackendKeys.PostgreSQL, (provider, key) =>
            new PostgreSQLTransactionManager(provider.GetRequiredKeyedService<PostgreSqlSession>(key)));
        services.AddKeyedSingleton(BackendKeys.PostgreSQL, (_, _) =>
            new PostgreSqlOptions
            {
                AllowClientSideEvaluation = true,
                TableNameResolver = _ => "books",
                SchemaNameResolver = _ => "public"
            });
        services.AddKeyedScoped<IProvider<Book>>(BackendKeys.PostgreSQL, (provider, key) =>
            new BasePostgreSQLProvider<Book>(
                provider.GetRequiredKeyedService<PostgreSqlOptions>(key),
                provider.GetRequiredKeyedService<PostgreSqlSession>(key)));
        services.AddKeyedScoped<IRepository<Book>>(BackendKeys.PostgreSQL, (provider, key) =>
            new BasePostgreSQLRepository<Book>(
                provider.GetRequiredKeyedService<PostgreSqlOptions>(key),
                provider.GetRequiredKeyedService<PostgreSqlSession>(key),
                provider.GetRequiredKeyedService<ITransactionManager>(key)));

        services.AddKeyedSingleton<IMongoClient>(BackendKeys.MongoDB, (_, _) =>
            new MongoClient(configuration.GetConnectionString("library-mongodb")
                ?? throw MissingConnection("library-mongodb")));
        services.AddKeyedSingleton<IMongoDatabase>(BackendKeys.MongoDB, (provider, key) =>
            provider.GetRequiredKeyedService<IMongoClient>(key).GetDatabase(
                new MongoUrl(configuration.GetConnectionString("library-mongodb")
                    ?? throw MissingConnection("library-mongodb")).DatabaseName
                    ?? throw new InvalidOperationException("The MongoDB test database name is required.")));
        services.AddKeyedSingleton(BackendKeys.MongoDB, (_, _) =>
            new MongoDBOptions
            {
                CollectionNameResolver = _ => "books"
            });
        services.AddKeyedScoped<MongoDBTransactionManager>(BackendKeys.MongoDB, (provider, key) =>
            new MongoDBTransactionManager(provider.GetRequiredKeyedService<IMongoClient>(key)));
        services.AddKeyedScoped<ITransactionManager>(BackendKeys.MongoDB, (provider, key) =>
            provider.GetRequiredKeyedService<MongoDBTransactionManager>(key));
        services.AddKeyedScoped<IProvider<Book>>(BackendKeys.MongoDB, (provider, key) =>
            new BaseMongoDBProvider<Book>(
                provider.GetRequiredKeyedService<IMongoDatabase>(key),
                provider.GetRequiredKeyedService<MongoDBOptions>(key),
                provider.GetRequiredKeyedService<MongoDBTransactionManager>(key)));
        services.AddKeyedScoped<IRepository<Book>>(BackendKeys.MongoDB, (provider, key) =>
            new BaseMongoDBRepository<Book>(
                provider.GetRequiredKeyedService<IMongoDatabase>(key),
                provider.GetRequiredKeyedService<MongoDBOptions>(key),
                provider.GetRequiredKeyedService<MongoDBTransactionManager>(key)));

        services.AddKeyedSingleton(BackendKeys.SqlServer, (_, _) =>
            new SqlServerOptions
            {
                AllowClientSideEvaluation = true,
                TableNameResolver = _ => "Books",
                SchemaNameResolver = _ => "dbo"
            });
        services.AddKeyedScoped<SqlServerSession>(BackendKeys.SqlServer, (_, _) =>
            new SqlServerSession(configuration.GetConnectionString("library-sqlserver")
                ?? throw MissingConnection("library-sqlserver")));
        services.AddKeyedScoped<ITransactionManager>(BackendKeys.SqlServer, (provider, key) =>
            new SqlServerTransactionManager(provider.GetRequiredKeyedService<SqlServerSession>(key)));
        services.AddKeyedScoped<IProvider<Book>>(BackendKeys.SqlServer, (provider, key) =>
            new BaseSqlServerProvider<Book>(
                provider.GetRequiredKeyedService<SqlServerOptions>(key),
                provider.GetRequiredKeyedService<SqlServerSession>(key)));
        services.AddKeyedScoped<IRepository<Book>>(BackendKeys.SqlServer, (provider, key) =>
            new BaseSqlServerRepository<Book>(
                provider.GetRequiredKeyedService<SqlServerOptions>(key),
                provider.GetRequiredKeyedService<SqlServerSession>(key),
                provider.GetRequiredKeyedService<ITransactionManager>(key)));

        return services;
    }

    private static InvalidOperationException MissingConnection(string name) =>
        new($"Connection string '{name}' is not configured.");
}
