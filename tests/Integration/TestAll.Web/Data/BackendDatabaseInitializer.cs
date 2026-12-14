using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using MongoDB.Driver;
using Npgsql;
using RepoStack;
using RepoStack.SqlServer;
using TestAll.Web.Models;

namespace TestAll.Web.Data;

public sealed class BackendDatabaseInitializer(
    IServiceScopeFactory scopeFactory,
    IConfiguration configuration,
    ILogger<BackendDatabaseInitializer> logger) : IHostedService
{
    private bool DestructiveResetAllowed =>
        configuration.GetValue<bool>("TestAll:AllowDestructiveReset");

    private bool validated;

    private void ValidateDatabases()
    {
        var prefix = configuration["TestAll:DatabasePrefix"];
        if (prefix is null || !System.Text.RegularExpressions.Regex.IsMatch(prefix, @"\Arepostack_test_[a-f0-9]{32}_\z") ||
            new NpgsqlConnectionStringBuilder(configuration.GetConnectionString("library")).Database != prefix + "ef" ||
            new NpgsqlConnectionStringBuilder(configuration.GetConnectionString("library-postgres")).Database != prefix + "pg" ||
            new SqlConnectionStringBuilder(configuration.GetConnectionString("library-sqlserver")).InitialCatalog != prefix + "sql" ||
            new MongoUrl(configuration.GetConnectionString("library-mongodb")!).DatabaseName != prefix + "mongo")
        {
            throw new InvalidOperationException("Refusing to reset databases outside this TestAll run.");
        }
        validated = true;
    }

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        if (!DestructiveResetAllowed)
        {
            throw new InvalidOperationException(
                "TestAll database reset is destructive and requires " +
                "TestAll:AllowDestructiveReset to be explicitly enabled.");
        }

        ValidateDatabases();
        await using var scope = scopeFactory.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<LibraryDbContext>();
        logger.LogInformation("Recreating all test databases.");
        await dbContext.Database.EnsureDeletedAsync(cancellationToken);
        await dbContext.Database.MigrateAsync(cancellationToken);

        await RecreatePostgreSqlAsync(scope.ServiceProvider, cancellationToken);
        await RecreateMongoDbAsync(scope.ServiceProvider, cancellationToken);
        await RecreateSqlServerAsync(scope.ServiceProvider, cancellationToken);

        await SeedAsync(scope.ServiceProvider, BackendKeys.PostgreSQL, cancellationToken);
        await SeedAsync(scope.ServiceProvider, BackendKeys.MongoDB, cancellationToken);
        await SeedAsync(scope.ServiceProvider, BackendKeys.SqlServer, cancellationToken);
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        if (!validated || !DestructiveResetAllowed)
        {
            return;
        }

        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<LibraryDbContext>()
                .Database.EnsureDeletedAsync(cancellationToken);
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Could not delete the EF Core test database.");
        }
    }

    private static async Task SeedAsync(
        IServiceProvider services,
        string backend,
        CancellationToken cancellationToken)
    {
        var repository = services.GetRequiredKeyedService<IRepository<Book>>(backend);
        var transactions = services.GetRequiredKeyedService<ITransactionManager>(backend);
        await transactions.BeginTransactionIfNotExistsAsync(cancellationToken);
        try
        {
            await repository.AddManyAsync(BookSeeds.Create(), cancellationToken);
            await transactions.CommitTransactionIfExistsAsync(cancellationToken);
        }
        finally
        {
            await transactions.RollbackTransactionIfExistsAsync();
        }
    }

    private static async Task RecreatePostgreSqlAsync(
        IServiceProvider services,
        CancellationToken cancellationToken)
    {
        var dataSource = services.GetRequiredKeyedService<NpgsqlDataSource>("postgresql-data-source");
        await using var command = dataSource.CreateCommand("""
            CREATE COLLATION IF NOT EXISTS testall_case_insensitive
                (provider = icu, locale = 'und-u-ks-level2', deterministic = false);
            DROP TABLE IF EXISTS books;
            CREATE TABLE books (
                id integer PRIMARY KEY,
                title character varying(200) NOT NULL,
                genre character varying(80) NOT NULL,
                subtitle character varying(200) COLLATE testall_case_insensitive,
                year integer NOT NULL,
                price numeric(10,2) NOT NULL,
                pages bigint NOT NULL,
                author_id integer NOT NULL
            );
            DROP TABLE IF EXISTS generated_books;
            CREATE TABLE generated_books (
                id integer GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY,
                title character varying(200) NOT NULL
            );
            DROP TABLE IF EXISTS "Generated Books";
            CREATE TABLE "Generated Books" (
                id integer GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY,
                title character varying(200) NOT NULL
            );
            CREATE SCHEMA IF NOT EXISTS dbo;
            DROP TABLE IF EXISTS dbo.quoted_books;
            CREATE TABLE dbo.quoted_books (
                "Id" integer PRIMARY KEY,
                "SELECT label" integer NOT NULL,
                row_number integer NOT NULL
            );
            """);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static async Task RecreateMongoDbAsync(
        IServiceProvider services,
        CancellationToken cancellationToken)
    {
        var database = services.GetRequiredKeyedService<IMongoDatabase>(BackendKeys.MongoDB);
        await database.DropCollectionAsync("books", cancellationToken);
        await database.CreateCollectionAsync("books", cancellationToken: cancellationToken);
    }

    private static async Task RecreateSqlServerAsync(
        IServiceProvider services,
        CancellationToken cancellationToken)
    {
        var session = services.GetRequiredKeyedService<SqlServerSession>(BackendKeys.SqlServer);
        var connection = await session.GetConnectionAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            DROP TABLE IF EXISTS dbo.Books;
            CREATE TABLE dbo.Books (
                Id int NOT NULL PRIMARY KEY,
                Title nvarchar(200) COLLATE Latin1_General_100_CI_AS_SC NOT NULL,
                Genre nvarchar(80) NOT NULL,
                Subtitle nvarchar(200) COLLATE Latin1_General_100_CI_AS_SC NULL,
                [Year] int NOT NULL,
                Price decimal(10,2) NOT NULL,
                Pages bigint NOT NULL,
                AuthorId int NOT NULL
            );
            DROP TABLE IF EXISTS dbo.quoted_books;
            CREATE TABLE dbo.quoted_books (
                Id int NOT NULL PRIMARY KEY,
                [SELECT label] int NOT NULL,
                row_number int NOT NULL
            );
            """;
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
