# RepoStack

[![Build and Test](https://github.com/dzmprt/RepoStack/actions/workflows/dotnet.yml/badge.svg)](https://github.com/dzmprt/RepoStack/actions/workflows/dotnet.yml)
![NuGet](https://img.shields.io/nuget/v/RepoStack)
![.NET 10](https://img.shields.io/badge/Version-.NET%2010-informational?style=flat&logo=dotnet)
![License](https://img.shields.io/github/license/dzmprt/RepoStack)

RepoStack gives .NET 10 applications a common API for querying data, saving
changes, and managing transactions with EF Core, PostgreSQL, SQL Server, or MongoDB.

Your application defines queries using C# expressions and works with generic
interfaces. The provider handles database access, so you can keep driver-specific
code in your infrastructure layer and reuse the same repository operations
across entity types.

## Navigation

- [How it works](#how-it-works)
- [Getting started](#getting-started)
- [Provider setup](#provider-setup)
  - [Entity Framework Core](#entity-framework-core)
  - [PostgreSQL](#postgresql)
  - [SQL Server](#sql-server)
  - [MongoDB](#mongodb)
  - [SQL mapping and query translation](#sql-mapping-and-query-translation)
- [Queries](#queries)
  - [Paging rules](#paging-rules)
- [Writes and transactions](#writes-and-transactions)
- [PureSpec](#purespec)
- [Examples](samples/)
- [License](#license)

## How it works

Each provider registers three interfaces from the `RepoStack` package.

| Inject | When you need to |
| --- | --- |
| `IProvider<T>` | Find, filter, sort, or count entities and select specific fields |
| `IRepository<T>` | Read data and insert, update, upsert, or delete entities |
| `ITransactionManager` | Commit several operations together or roll them back |

## Getting started

Install the [provider package](#provider-setup) in the project that configures
dependency injection. The following command installs the PostgreSQL provider.

```bash
dotnet add package RepoStack.PostgreSQL --prerelease
```

If your application layer is a separate project, it only needs the `RepoStack`
package. After registering a provider, inject `IProvider<T>` for read-only access
or `IRepository<T>` for both reads and writes.

## Provider setup

Choose the registration for your database. The examples use `services` for
your application's `IServiceCollection` and `connectionString` for the
connection string from your configuration.

### Entity Framework Core

Install `RepoStack.EntityFrameworkCore` and the EF Core provider for your
database. This example uses `Microsoft.EntityFrameworkCore.SqlServer`.

```csharp
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RepoStack.EntityFrameworkCore;

services.AddDbContext<AppDbContext>(options => options.UseSqlServer(connectionString));
services.AddRepoStackEntityFrameworkCore<AppDbContext>();
```

If you already registered your context, only the last line is needed.
RepoStack returns detached entities. Call `UpdateAsync` to save changes.

### PostgreSQL

Use `RepoStack.PostgreSQL` for direct access through Npgsql. You can pass
an existing `NpgsqlDataSource` in place of the connection string.

```csharp
using RepoStack.PostgreSQL;

services.AddRepoStackPostgreSQL(connectionString);
```

The provider uses the `public` schema and converts type and property names
to `snake_case` by default.

### SQL Server

Use `RepoStack.SqlServer` for direct access through `Microsoft.Data.SqlClient`.
The default schema is `dbo`. To use another schema, set `SchemaNameResolver`.

```csharp
using RepoStack.SqlServer;

services.AddRepoStackSqlServer(connectionString,
    options => options.SchemaNameResolver = _ => "sales");
```

### MongoDB

Install `RepoStack.MongoDB` and supply the database name. The provider uses
the entity type name as the collection name unless you override it.

```csharp
using RepoStack.MongoDB;

services.AddRepoStackMongoDB(connectionString, databaseName,
    options => options.CollectionNameResolver = type => type.Name.ToLowerInvariant());
```

You can also pass an existing `IMongoClient` and database name, or an
`IMongoDatabase`. Updates and deletes require a mapped `_id`. Batch writes
require transaction support, such as a replica set.

### SQL mapping and query translation

The native PostgreSQL and SQL Server providers support `[Table]`, `[Column]`,
`[Key]`, `[NotMapped]`, and `[DatabaseGenerated]`. Mark generated keys explicitly.
Custom `ApplyQuery` implementations require `AllowClientSideEvaluation = true`,
which loads the entire table into memory.

## Queries

Pass a predicate directly for a simple lookup. Use `Query<T>` for filtering,
ordering, and paging, or `Query<T, TResult>` to select a field or DTO.

For example, given an injected `IProvider<Book> books`, you can fetch a page
of titles and count all available books using the same filter.

```csharp
var query = new Query<Book, string>(
    predicate: book => book.IsAvailable,
    selector: book => book.Title,
    orderings: [new QueryOrder<Book, string>(book => book.Title)],
    limit: 20,
    offset: 0);

string[] titles = await books.ToArrayAsync(query, ct);
long total = await books.CountAsync(query, ct);
```

Each call executes a separate query. `ToArrayAsync` returns up to 20 titles,
while `CountAsync` counts every match.

See the [samples folder](samples/) for complete console and Web API examples.

### Paging rules

| Operation | Rows considered after filtering |
| --- | --- |
| `CountAsync`, `First*`, `Single*`, `DeleteAsync` | All matches, ignoring offset and limit |
| `ToArrayAsync`, `AnyAsync`, `DeleteManyAsync` | Only the requested page |
| `MinAsync`, `MaxAsync` | The requested page, returning null for an empty page |
| `DistinctAsync` | Unique results, then offset and limit |

Built-in paged queries and `First*` use the primary key to break ties.
Supported LINQ expressions and string comparisons vary by provider.

## Writes and transactions

Use `AddAsync` to insert an entity, `UpdateAsync` when the key must already
exist, and `UpsertAsync` to insert or update by key. Updates and upserts
return the number of inserted or changed entities.

`DeleteAsync` throws unless exactly one entity matches. `DeleteManyAsync`
returns the number deleted. **Passing a null predicate to `DeleteManyAsync`
deletes all entities.**

Batch operations such as `AddManyAsync` and `UpdateManyAsync` are atomic.
To commit several operations together, inject `ITransactionManager` from the
same scope as the repository.

```csharp
await transactions.BeginTransactionIfNotExistsAsync(ct);
try
{
    await repository.AddManyAsync(newEntities, ct);
    await repository.UpdateManyAsync(existingEntities, ct);
    await transactions.CommitTransactionIfExistsAsync(ct);
}
catch
{
    await transactions.RollbackTransactionIfExistsAsync();
    throw;
}
```

A failed or canceled write rolls back the entire transaction, including earlier
writes. If you enable `StartTransactionsBeforeAnyModification`, the first write
starts a transaction and your code is responsible for committing it.

## PureSpec

The optional `RepoStack.PureSpecExtension` package lets you reuse
[PureSpec](https://github.com/dzmprt/PureSpec) specifications with any provider.

```csharp
var query = specification.ToQuery(limit: 20);
var matches = await provider.ToArrayAsync(query, ct);
```

## License

[MIT License](LICENSE)
