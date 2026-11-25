# RepoStack

[![Build and Test](https://github.com/dzmprt/RepoStack/actions/workflows/dotnet.yml/badge.svg)](https://github.com/dzmprt/RepoStack/actions/workflows/dotnet.yml)
![NuGet](https://img.shields.io/nuget/v/RepoStack)
![.NET 10](https://img.shields.io/badge/Version-.NET%2010-informational?style=flat&logo=dotnet)
![License](https://img.shields.io/github/license/dzmprt/RepoStack)

Database-agnostic repository and query abstractions for .NET applications.

## Navigation

- [Getting started](#getting-started)
- [Packages](#packages)
- [Contracts](#contracts)
- [Mutations](#mutations)
- [Transactions](#transactions)
- [Providers](#providers)
  - [Entity Framework Core](#entity-framework-core)
  - [PostgreSQL](#postgresql)
  - [SQL Server](#sql-server)
  - [MongoDB](#mongodb)
- [PureSpec](#purespec)
- [License](#license)

## Getting started

PostgreSQL is used as the example. Configuration for the other providers is available in [Providers](#providers).

### 1. Install the package

```bash
# Application layer
dotnet add package RepoStack --prerelease

# Infrastructure layer
dotnet add package RepoStack.PostgreSQL --prerelease
```

### 2. Add configuration

```csharp
services.AddRepoStackPostgreSQL(
    connectionString,
    options => options.StartTransactionsBeforeAnyModification = true);
```

This starts a transaction on the first write. The caller must [commit or roll it back](#transactions).

### 3. Use the repository

```csharp
public sealed class BookService(IRepository<Book> books)
{
    public ValueTask<Book[]> GetAvailableAsync(
        CancellationToken cancellationToken) =>
        books.ToArrayAsync(book => book.IsAvailable, cancellationToken);
}
```

## Packages

| Package | Implementation |
| --- | --- |
| `RepoStack` | Core contracts |
| `RepoStack.EntityFrameworkCore` | EF Core |
| `RepoStack.PostgreSQL` | Npgsql |
| `RepoStack.SqlServer` | Microsoft.Data.SqlClient |
| `RepoStack.MongoDB` | MongoDB Driver |
| `RepoStack.PureSpecExtension` | PureSpec query adapters |

## Contracts

- `IProvider<TEntity>` provides asynchronous reads, queries, projections, aggregates, and existence checks.
- `IRepository<TEntity>` adds mutations: add, update, upsert, and delete, individually or in batches.
- `Query<TEntity>` and `Query<TEntity, TResult>` describe filtering, ordering, paging, and optional projection.
- `QueryOrder<TEntity, TKey>` describes ascending or descending ordering.
- `ITransactionManager` controls a scoped transaction.

```csharp
var query = new Query<Book, BookListItem>(
    predicate: book => book.IsAvailable,
    selector: book => new BookListItem(book.Id, book.Title),
    orderings: [new QueryOrder<Book, long>(book => book.Id)],
    offset: 20,
    limit: 20);

BookListItem[] books = await provider.ToArrayAsync(query, cancellationToken);
```

Simple reads also accept a predicate, ordering, and paging directly. `First*`, `Single*`, and
`CountAsync` ignore paging; `DistinctAsync` applies it after removing duplicates. `MinAsync` and
`MaxAsync` support `long` and `string` selectors. LINQ expression support and string comparison
rules vary by backend.

## Mutations

```csharp
await repository.AddAsync(book, cancellationToken);
await repository.UpdateAsync(book, cancellationToken);
await repository.UpsertAsync(book, cancellationToken);

int deleted = await repository.DeleteManyAsync(
    new Query<Book>(book => book.IsArchived),
    cancellationToken);
```

All mutations have batch variants. `UpdateManyAsync` throws `InvalidOperationException` and
rejects the entire batch if any key is missing. Use `UpsertManyAsync` to insert missing entities.

## Transactions

Start a transaction explicitly or enable automatic startup in the provider registration. The caller
commits or rolls back:

```csharp
await transactions.BeginTransactionIfNotExistsAsync(cancellationToken);
try
{
    await repository.AddManyAsync(books, cancellationToken);
    await transactions.CommitTransactionIfExistsAsync(cancellationToken);
}
finally
{
    await transactions.RollbackTransactionIfExistsAsync();
}
```

## Providers

Each registration adds `IProvider<TEntity>`, `IRepository<TEntity>`, and `ITransactionManager`.

### Entity Framework Core

```csharp
services
    .AddDbContext<DbContext, BooksDbContext>(options =>
        options.UseSqlServer(connectionString))
    .AddRepoStackEntityFrameworkCore();
```

### PostgreSQL

```csharp
services.AddRepoStackPostgreSQL(connectionString,
    options => options.TableNameResolver = type => type.Name.ToLowerInvariant());
```

An existing `NpgsqlDataSource` can replace the connection string. Both SQL providers support
`[Table]`, `[Column]`, `[Key]`, `[NotMapped]`, and `[DatabaseGenerated]`. Mark database-generated keys
explicitly. PostgreSQL upserts with explicit identity values require `UPDATE` and either `USAGE` or `SELECT`
on the sequence.

### SQL Server

```csharp
services.AddRepoStackSqlServer(
    connectionString,
    options => options.SchemaNameResolver = _ => "sales");
```

### MongoDB

```csharp
services.AddRepoStackMongoDB(
    connectionString,
    "books",
    options => options.CollectionNameResolver = _ => "items");
```

An `IMongoClient` or `IMongoDatabase` may be supplied instead. Updates and deletes require a BSON
`_id`. Batch writes require a transaction-capable deployment and an active transaction. Begin one
explicitly or enable `StartTransactionsBeforeAnyModification`; otherwise batch writes throw
`NotSupportedException`. Single-entity operations can run without a transaction.

## PureSpec

`RepoStack.PureSpecExtension` adapts [PureSpec](https://github.com/dzmprt/PureSpec) specifications
to RepoStack queries:

```csharp
Book[] books = await provider.ToArrayAsync(
    specification.ToQuery(
        ordering: book => book.Title,
        limit: 20),
    cancellationToken);
```

## License

[MIT License](LICENSE).
