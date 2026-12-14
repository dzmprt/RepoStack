using System.Diagnostics;
using System.Globalization;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using RepoStack;
using TestAll.Web.Data;
using TestAll.Web.Models;

const string Report = "bin/benchmark.md.partial";
const int Rounds = 7;
const int Operations = 20;
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

try
{
    if (Environment.GetEnvironmentVariable("REPOSTACK_BENCHMARK") != "1")
        throw new InvalidOperationException("Run through scripts/benchmark.sh with disposable databases.");

    var config = new ConfigurationManager();
    config.AddEnvironmentVariables();
    await using var sqlite = new SqliteConnection("Data Source=:memory:");
    await sqlite.OpenAsync();
    await using var main = Services(options => options.UseNpgsql(config.GetConnectionString("library")));
    await using var sql = Services(options => options.UseSqlServer(config.GetConnectionString("library-sqlserver")));
    await using var local = Services(options => options.UseSqlite(sqlite));

    ServiceProvider Services(Action<DbContextOptionsBuilder> configure) =>
        new ServiceCollection()
            .AddDbContext<LibraryDbContext>(configure)
            .AddTestAllBackends(config)
            .AddScoped<BackendResolver>()
            .BuildServiceProvider(validateScopes: true);

    await using (var scope = local.CreateAsyncScope())
        await scope.ServiceProvider.GetRequiredService<LibraryDbContext>().Database.EnsureCreatedAsync();

    Target[] targets =
    [
        new("EF PostgreSQL", main, BackendKeys.EntityFrameworkCore),
        new("PostgreSQL", main, BackendKeys.PostgreSQL),
        new("MongoDB", main, BackendKeys.MongoDB),
        new("SQL Server", main, BackendKeys.SqlServer),
        new("EF SQL Server", sql, BackendKeys.EntityFrameworkCore),
        new("EF SQLite", local, BackendKeys.EntityFrameworkCore)
    ];

    // Both SQL Server adapters share the same table.
    foreach (var target in targets.Where(t => t.Services != sql))
    {
        await target.Run(async backend =>
        {
            foreach (var batch in Enumerable.Range(1001, 1000).Select(BookFor).Chunk(100))
                await backend.Repository.AddManyAsync(batch, default);
        });
    }

    var point = new Query<Book>(b => b.Id == 1500);
    var range = new Query<Book>(b => b.Id > 1000);
    var page = new Query<Book>(range.Predicate, [new QueryOrder<Book, int>(b => b.Id)], 50, 100);
    var titles = new Query<Book, string>(range.Predicate, b => b.Title, page.Orderings, 50, 100);
    var scratch = new Query<Book>(b => b.Id == 3000);
    var batchRows = Enumerable.Range(3001, 20).Select(BookFor).ToArray();

    await File.WriteAllTextAsync(Report, """
        | Operation | Adapter | Median µs/op | Median KiB/op |
        |---|---|---:|---:|

        """);
    await Compare("Single", async b => Check((await b.Provider.SingleAsync(point, default)).Id == 1500));
    await Compare("Count", async b => Check(await b.Provider.CountAsync(range, default) == 1000));
    await Compare("Page 50", async b =>
    {
        var rows = await b.Provider.ToArrayAsync(page, default);
        Check(rows.Length == 50 && rows[0].Id == 1101 && rows[^1].Id == 1150);
    });
    await Compare("Project 50", async b =>
    {
        var rows = await b.Provider.ToArrayAsync(titles, default);
        Check(rows.Length == 50 && rows[0] == "Book 1101" && rows[^1] == "Book 1150");
    });
    await Compare("Read 1000", async b => Check((await b.Provider.ToArrayAsync(range, default)).Length == 1000));
    await Compare("CRUD commit", async b =>
    {
        await b.Transactions.BeginTransactionIfNotExistsAsync(default);
        try
        {
            var book = BookFor(3000);
            await b.Repository.AddAsync(book, default);
            book.Year++;
            Check(await b.Repository.UpdateAsync(book, default) == 1);
            Check((await b.Provider.SingleAsync(scratch, default)).Year == book.Year);
            Check(await b.Repository.DeleteAsync(scratch, default) == 1);
            await b.Transactions.CommitTransactionIfExistsAsync(default);
        }
        finally
        {
            await b.Transactions.RollbackTransactionIfExistsAsync();
        }
    });
    await Compare("Add 20 rollback", async b =>
    {
        await b.Transactions.BeginTransactionIfNotExistsAsync(default);
        try
        {
            await b.Repository.AddManyAsync(batchRows, default);
        }
        finally
        {
            await b.Transactions.RollbackTransactionIfExistsAsync();
        }
    });
    foreach (var target in targets)
        await target.Run(async b => Check(await b.Provider.CountAsync(range, default) == 1000));

    async Task Compare(string name, Func<BackendContext, Task> operation)
    {
        foreach (var target in targets)
            for (var i = 0; i < Operations; i++)
                await target.Run(operation);

        var times = new double[targets.Length, Rounds];
        var allocations = new double[targets.Length, Rounds];
        for (var round = 0; round < Rounds; round++)
        {
            for (var i = 0; i < targets.Length; i++)
            {
                var index = (i + round) % targets.Length;
                var target = targets[index];
                var before = GC.GetTotalAllocatedBytes(precise: true);
                var start = Stopwatch.GetTimestamp();
                for (var j = 0; j < Operations; j++)
                    await target.Run(operation);
                var elapsed = Stopwatch.GetElapsedTime(start);
                var bytes = GC.GetTotalAllocatedBytes(precise: true) - before;
                times[index, round] = elapsed.TotalMicroseconds / Operations;
                allocations[index, round] = bytes / 1024d / Operations;
            }
        }

        for (var i = 0; i < targets.Length; i++)
        {
            double Median(double[,] samples) =>
                Enumerable.Range(0, Rounds).Select(r => samples[i, r]).Order().ElementAt(Rounds / 2);
            await File.AppendAllTextAsync(Report,
                $"| {name} | {targets[i].Name} | {Median(times):F1} | {Median(allocations):F1} |\n");
        }
    }
}
catch (Exception error)
{
    await File.AppendAllTextAsync(Report, error.ToString());
    throw;
}

File.Move(Report, "bin/benchmark.md", overwrite: true);

static Book BookFor(int id) => new()
{
    Id = id, Title = $"Book {id}", Genre = "Fiction", Year = 2000, Price = 10, Pages = 250, AuthorId = 1
};

static void Check(bool valid)
{
    if (!valid)
        throw new InvalidOperationException("Unexpected benchmark result.");
}

sealed record Target(string Name, ServiceProvider Services, string Key)
{
    public async Task Run(Func<BackendContext, Task> operation)
    {
        await using var scope = Services.CreateAsyncScope();
        await operation(scope.ServiceProvider.GetRequiredService<BackendResolver>().Resolve(Key));
    }
}
