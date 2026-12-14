using System.Text.Json;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RepoStack.EntityFrameworkCore;
using RepoStack;
using PureSpec;

await using var connection = new SqliteConnection("Data Source=:memory:");
await connection.OpenAsync();

var services = new ServiceCollection();
services.AddDbContext<SampleDbContext>(options => options.UseSqlite(connection));
services.AddRepoStackEntityFrameworkCore<SampleDbContext>();

await using var serviceProvider = services.BuildServiceProvider();
await using var scope = serviceProvider.CreateAsyncScope();
var context = scope.ServiceProvider.GetRequiredService<SampleDbContext>();
await context.Database.EnsureCreatedAsync();

var repository = scope.ServiceProvider.GetRequiredService<IRepository<Product>>();
var provider = scope.ServiceProvider.GetRequiredService<IProvider<Product>>();
var transactionManager = scope.ServiceProvider.GetRequiredService<ITransactionManager>();
var cancellationToken = CancellationToken.None;

if (args.Contains("--benchmark"))
{
    await MeasureTrackerCostAsync(context, repository);
    return;
}

var products = new[]
{
	new Product { Name = "Keyboard", Category = "Hardware", Price = 80, Stock = 12 },
	new Product { Name = "Monitor", Category = "Hardware", Price = 240, Stock = 5 },
	new Product { Name = "Notebook", Category = "Stationery", Price = 8, Stock = 40 }
};

await repository.AddManyAsync(products, cancellationToken);

var extraProduct = new Product { Name = "Pen", Category = "Stationery", Price = 3, Stock = 100 };
await repository.AddAsync(extraProduct, cancellationToken);

var orderedHardware = new Query<Product>(
	product => product.Category == "Hardware",
	[
		new QueryOrder<Product, int>(product => product.Price, descending: true),
		new QueryOrder<Product, string>(product => product.Name)
	],
	limit: 1,
	offset: 0);
var hardwareNames = new Query<Product, string>(
	product => product.Category == "Hardware",
	product => product.Name,
	new[] { new QueryOrder<Product, int>(product => product.Price, descending: true) });
var monitorQuery = new Query<Product>(product => product.Name == "Monitor");
var monitorNameQuery = new Query<Product, string>(product => product.Name == "Monitor", product => product.Name);

var byId = new Query<Product>(orderings: [new QueryOrder<Product, int>(p => p.Id)]);
Console.WriteLine($"All: {JsonSerializer.Serialize(await provider.ToArrayAsync(byId, cancellationToken))}");
Console.WriteLine($"Filtered and paged: {JsonSerializer.Serialize(await provider.ToArrayAsync(orderedHardware, cancellationToken))}");
Console.WriteLine($"Projected: {JsonSerializer.Serialize(await provider.ToArrayAsync(hardwareNames, cancellationToken))}");
Console.WriteLine($"First: {(await provider.FirstOrDefaultAsync(byId, cancellationToken))?.Name}");
Console.WriteLine($"First filtered: {(await provider.FirstOrDefaultAsync(monitorQuery, cancellationToken))?.Name}");
Console.WriteLine($"First projected: {await provider.FirstOrDefaultAsync(monitorNameQuery, cancellationToken)}");
Console.WriteLine($"Single filtered: {(await provider.SingleOrDefaultAsync(monitorQuery, cancellationToken))?.Name}");
Console.WriteLine($"Single projected: {await provider.SingleOrDefaultAsync(monitorNameQuery, cancellationToken)}");
Console.WriteLine($"Single required: {(await provider.SingleAsync(monitorQuery, cancellationToken)).Name}");
Console.WriteLine($"Single projected required: {await provider.SingleAsync(monitorNameQuery, cancellationToken)}");
Console.WriteLine($"Count all: {await provider.CountAsync(cancellationToken)}");
Console.WriteLine($"Count filtered: {await provider.CountAsync(orderedHardware, cancellationToken)}");
Console.WriteLine($"Count projected: {await provider.CountAsync(hardwareNames, cancellationToken)}");
Console.WriteLine($"Any all: {await provider.AnyAsync(cancellationToken)}");
Console.WriteLine($"Any filtered: {await provider.AnyAsync(orderedHardware, cancellationToken)}");
Console.WriteLine($"Any projected: {await provider.AnyAsync(hardwareNames, cancellationToken)}");

var categories = await provider.DistinctAsync(
    new Query<Product, string>(null, item => item.Category, [new QueryOrder<Product, string>(p => p.Category)]), cancellationToken);
Console.WriteLine($"Categories: {string.Join(", ", categories)}");
Console.WriteLine($"Prices: {await provider.MinAsync(p => p.Price, cancellationToken)} .. {await provider.MaxAsync(p => p.Price, cancellationToken)}");
var stocked = new Specification<Product>(product => product.Stock > 0);
Console.WriteLine($"In stock: {await provider.CountAsync(stocked.ToQuery(), cancellationToken)}");

products[0].Stock = 10;
await repository.UpdateAsync(products[0], cancellationToken);

products[1].Stock = 3;
products[2].Price = 9;
await repository.UpdateManyAsync(new[] { products[1], products[2] }, cancellationToken);

Console.WriteLine($"Unchanged upsert: {await repository.UpsertAsync(products[0], cancellationToken)}");
products[1].Stock++;
Console.WriteLine($"Changed in batch: {await repository.UpsertManyAsync(products, cancellationToken)}");

var removed = await repository.DeleteManyAsync(
	new Query<Product>(product => product.Category == "Stationery"), cancellationToken);
Console.WriteLine($"Deleted in batch: {removed}");

await repository.DeleteAsync(new Query<Product>(product => product.Name == "Monitor"), cancellationToken);
var remaining = await provider.SingleOrDefaultAsync(cancellationToken);
Console.WriteLine($"Single remaining: {remaining?.Name}");
Console.WriteLine($"Single remaining required: {(await provider.SingleAsync(cancellationToken)).Name}");

var rollbackProduct = new Product { Name = "Rolled back", Category = "Demo", Price = 1, Stock = 1 };
await transactionManager.BeginTransactionIfNotExistsAsync(cancellationToken);
try
{
    await repository.AddAsync(rollbackProduct, cancellationToken);
    await repository.AddAsync(new Product { Id = products[0].Id, Name = "Duplicate" }, cancellationToken);
    await transactionManager.CommitTransactionIfExistsAsync(cancellationToken);
}
catch (DbUpdateException)
{
    Console.WriteLine("Duplicate key rolled back both inserts.");
}
finally
{
    await transactionManager.RollbackTransactionIfExistsAsync();
}

Console.WriteLine($"Transaction active after rollback: {transactionManager.IsTransactionStarted}");
Console.WriteLine($"Rolled back item exists: {await provider.AnyAsync(new Query<Product>(product => product.Name == "Rolled back"), cancellationToken)}");
var count = await provider.CountAsync(cancellationToken);
Console.WriteLine($"Remaining: {count}");
if (count != 1 || transactionManager.IsTransactionStarted ||
    await provider.AnyAsync(p => p.Name == "Rolled back", cancellationToken))
{
    throw new InvalidOperationException("The transaction did not roll back.");
}

static async Task MeasureTrackerCostAsync(SampleDbContext db, IRepository<Product> products)
{
    var target = new Product { Name = "Benchmark" };
    await products.AddAsync(target, default);
    foreach (var size in new[] { 0, 100, 1_000, 10_000 })
    {
        db.ChangeTracker.Clear();
        db.AttachRange(Enumerable.Range(1, size).Select(i => new Product { Id = -i }));
        target.Stock++;
        await products.UpdateAsync(target, default);
        const int rounds = 10;
        var started = System.Diagnostics.Stopwatch.StartNew();
        var before = GC.GetTotalAllocatedBytes(true);
        for (var i = 0; i < rounds; i++)
        {
            target.Stock++;
            await products.UpdateAsync(target, default);
        }
        var bytes = GC.GetTotalAllocatedBytes(true) - before;
        Console.WriteLine($"{size} tracked: {started.Elapsed.TotalMilliseconds / rounds:F2} ms, {bytes / rounds:N0} bytes per update");
    }
}

public sealed class Product
{
	public int Id { get; set; }
	public string Name { get; set; } = string.Empty;
	public string Category { get; set; } = string.Empty;
	public int Price { get; set; }
	public int Stock { get; set; }
}

public sealed class SampleDbContext(DbContextOptions<SampleDbContext> options) : DbContext(options)
{
	public DbSet<Product> Products => Set<Product>();
}