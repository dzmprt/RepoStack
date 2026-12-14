using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using RepoStack;
using RepoStack.EntityFrameworkCore;
using TestAll.Web.Data;
using TestAll.Web.Models;

namespace TestAll.Tests;

public sealed class ContractServices : IAsyncLifetime
{
    private ServiceProvider? services;

    public Task InitializeAsync()
    {
        var configuration = new ConfigurationManager();
        configuration.AddEnvironmentVariables();
        services = new ServiceCollection()
            .AddDbContext<LibraryDbContext>(options => options.UseNpgsql(
                configuration.GetConnectionString("library")
                ?? throw new InvalidOperationException("ConnectionStrings__library is required.")))
            .AddTestAllBackends(configuration)
            .AddScoped<BackendResolver>()
            .BuildServiceProvider(validateScopes: true);
        return Task.CompletedTask;
    }

    public Func<ContractScope> Bind(string key) => () =>
    {
        var scope = (services ?? throw new InvalidOperationException("Contract services are not initialized."))
            .CreateAsyncScope();
        return new ContractScope(scope, key);
    };

    public async Task DisposeAsync()
    {
        if (services is not null)
            await services.DisposeAsync();
    }
}

public sealed class ContractScope(AsyncServiceScope scope, string? key = null) : IAsyncDisposable
{
    public BackendContext Backend => key is null
        ? new BackendContext(scope.ServiceProvider.GetRequiredService<IProvider<Book>>(),
            scope.ServiceProvider.GetRequiredService<IRepository<Book>>(),
            scope.ServiceProvider.GetRequiredService<ITransactionManager>())
        : scope.ServiceProvider.GetRequiredService<BackendResolver>().Resolve(key);

    public ValueTask DisposeAsync() => scope.DisposeAsync();
}

public abstract class EfContractServices : IAsyncLifetime
{
    private ServiceProvider? services;

    protected abstract void Configure(DbContextOptionsBuilder options);

    public virtual Task InitializeAsync()
    {
        services = new ServiceCollection()
            .AddDbContext<LibraryDbContext>(Configure)
            .AddRepoStackEntityFrameworkCore<LibraryDbContext>()
            .BuildServiceProvider(validateScopes: true);
        return Task.CompletedTask;
    }

    protected AsyncServiceScope CreateScope() =>
        (services ?? throw new InvalidOperationException("Contract services are not initialized.")).CreateAsyncScope();

    public ContractScope OpenScope() => new(CreateScope());

    public virtual async Task DisposeAsync()
    {
        if (services is not null)
            await services.DisposeAsync();
    }
}

public sealed class SqliteServices : EfContractServices
{
    private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("repostack-");

    protected override void Configure(DbContextOptionsBuilder options) =>
        options.UseSqlite(new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder
        {
            DataSource = Path.Combine(directory.FullName, "library.db"),
            Pooling = false
        }.ToString());

    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        await using var scope = CreateScope();
        await scope.ServiceProvider.GetRequiredService<LibraryDbContext>().Database.EnsureCreatedAsync();
    }

    public override async Task DisposeAsync()
    {
        await base.DisposeAsync();
        directory.Delete(recursive: true);
    }
}

public sealed class EfSqlServerServices : EfContractServices
{
    protected override void Configure(DbContextOptionsBuilder options) =>
        options.UseSqlServer(Environment.GetEnvironmentVariable("ConnectionStrings__library-sqlserver")
            ?? throw new InvalidOperationException("ConnectionStrings__library-sqlserver is required."));
}

[Collection(AbstractionContractCollection.Name)]
[Trait("Category", "AbstractionContract")]
public sealed class EfSqlServerContractTests(EfSqlServerServices services)
    : AbstractionContractTests(services.OpenScope), IClassFixture<EfSqlServerServices>;

[Trait("Category", "AbstractionContract")]
public sealed class SqliteContractTests(SqliteServices services)
    : AbstractionContractTests(services.OpenScope), IClassFixture<SqliteServices>;

// The HTTP exercises also read the entire seeded library. Do not expose temporary rows to them.
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class AbstractionContractCollection : ICollectionFixture<ContractServices>
{
    public const string Name = "RepoStack contracts";
}

[Collection(AbstractionContractCollection.Name)]
[Trait("Category", "AbstractionContract")]
public sealed class EfCoreContractTests(ContractServices services)
    : AbstractionContractTests(services.Bind(BackendKeys.EntityFrameworkCore));

[Collection(AbstractionContractCollection.Name)]
[Trait("Category", "AbstractionContract")]
public sealed class MongoDbContractTests(ContractServices services)
    : AbstractionContractTests(services.Bind(BackendKeys.MongoDB));

[Collection(AbstractionContractCollection.Name)]
[Trait("Category", "AbstractionContract")]
public sealed class PostgreSqlContractTests(ContractServices services)
    : AbstractionContractTests(services.Bind(BackendKeys.PostgreSQL));

[Collection(AbstractionContractCollection.Name)]
[Trait("Category", "AbstractionContract")]
public sealed class SqlServerContractTests(ContractServices services)
    : AbstractionContractTests(services.Bind(BackendKeys.SqlServer));

public abstract partial class AbstractionContractTests(Func<ContractScope> openScope)
{
    private const int Start = 10_000;
    private const int End = Start + 8;
    private static readonly CancellationToken Token = CancellationToken.None;
    private static readonly Expression<Func<Book, bool>> InRange = book => book.Id >= Start && book.Id < End;
    private static readonly Query<Book> Range = new(InRange);
    private static readonly QueryOrder<Book, int> ById = new(book => book.Id);

    private async Task WithRows(Book[] rows,
        Func<IProvider<Book>, IRepository<Book>, ITransactionManager, Task> exercise)
    {
        await using var scope = openScope();
        var (provider, repository, transactions) = scope.Backend;
        Assert.False(await repository.AnyAsync(Range, Token), "The reserved contract test IDs are already in use.");
        try
        {
            if (rows.Length > 0)
            {
                await transactions.BeginTransactionIfNotExistsAsync(Token);
                await repository.AddManyAsync(rows, Token);
                await transactions.CommitTransactionIfExistsAsync(Token);
            }
            await exercise(provider, repository, transactions);
        }
        finally
        {
            try
            {
                await transactions.RollbackTransactionIfExistsAsync();
            }
            finally
            {
                await using var cleanup = openScope();
                var (_, cleanupRepository, cleanupTransactions) = cleanup.Backend;
                await cleanupTransactions.BeginTransactionIfNotExistsAsync(Token);
                try
                {
                    await cleanupRepository.DeleteManyAsync(Range, Token);
                    await cleanupTransactions.CommitTransactionIfExistsAsync(Token);
                }
                finally
                {
                    await cleanupTransactions.RollbackTransactionIfExistsAsync();
                }
            }
        }
    }

    private static Book BookAt(int index, int year = 1, long pages = 10, string? subtitle = null) =>
        new()
        {
            Id = Start + index,
            AuthorId = 1,
            Title = subtitle is null ? "ALPHA" : "ALPHABETA",
            Subtitle = subtitle,
            Genre = "Contract",
            Year = year,
            Pages = pages,
            Price = pages / 4m
        };

    private static Book[] QueryRows() =>
    [
        BookAt(0, 0, 0),
        BookAt(1, 0, 4, "BETA"),
        BookAt(2, 1, 7, "GAMMA"),
        BookAt(3, 1, 10),
        BookAt(4, 2, 13, "BETA"),
        BookAt(5, 2, 16, "")
    ];

    private async Task AssertPersisted(params (int Index, long Pages)[] expected)
    {
        await using var scope = openScope();
        await AssertRows(scope.Backend.Provider, expected);
    }

    private static async Task AssertRows(IProvider<Book> provider, params (int Index, long Pages)[] expected)
    {
        var rows = await provider.ToArrayAsync(Range, Token);
        Assert.Equal(expected, rows.OrderBy(book => book.Id).Select(book => (book.Id - Start, book.Pages)));
    }
}
