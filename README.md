# RepoStack

RepoStack is a data access abstraction for .NET 10+. It lets application code query and modify data and manage transactions independently of the underlying storage technology. It supports [conditional inserts and updates](#conditional-writes) and [repository hooks](#repository-hooks) that run before and after writes.

- Use `IProvider<TEntity>` to read data.
- Use `Query<TEntity>` to describe filters, ordering and paging. Use `Query<TEntity, TResult>` to project results.
- Use `IRepository<TEntity>` to read, insert, update and delete entities.
- Use `ITransactionManager` to begin, commit and roll back transactions.

## Contents

- [Install](#install)
- [Read and project](#read-and-project)
- [Read behavior](#read-behavior)
- [Write rules](#write-rules)
- [Conditional writes](#conditional-writes)
  - [Conditional insert](#conditional-insert)
  - [Conditional update](#conditional-update)
- [Transaction management](#transaction-management)
- [Repository hooks](#repository-hooks)
  - [OnBeforeStateChangeAsync](#onbeforestatechangeasync)
  - [OnAfterStateChangeAsync](#onafterstatechangeasync)
  - [Override repository hooks](#override-repository-hooks)
- [Failure and retry](#failure-and-retry)
- [Entity Framework Core adapter](#entity-framework-core-adapter)
  - [Registration](#registration)
  - [Tracking and query execution](#tracking-and-query-execution)
  - [Saving changes](#saving-changes)
  - [Failed contexts](#failed-contexts)

## Install

Reference the core package in your application project.

```sh
dotnet add package RepoStack --prerelease
```

Register an implementation of the interfaces in your infrastructure project. You can use the [Entity Framework Core adapter](#entity-framework-core-adapter) or provide your own implementation.

## Read and project

Use `IProvider<TEntity>` to read entities. Pass a `Query<TEntity>` to filter, order and page results. Use `Query<TEntity, TResult>` with a selector to return only the values you need.

Import `RepoStack` for the convenience overloads in `ProviderExtensions`. The core interfaces accept query descriptions. Use `source.ApplyQuery(query)` to apply a description to an existing `IQueryable`. The LINQ extensions use only explicit ordering.

**Example**

```csharp
var authors = await provider.ToArrayAsync(a => a.LastName == "SMITH", ct);

var query = new Query<Author, string>(
    predicate: a => a.LastName.StartsWith("S"),
    selector: a => a.FirstName,
    orderings: [
        new QueryOrder<Author, string>(a => a.LastName),
        new QueryOrder<Author, int>(a => a.AuthorId, descending: true)
    ],
    limit: 20,
    offset: 40);

var total = await provider.CountAsync(query, ct);
var names = await provider.ToArrayAsync(query, ct);
```

## Read behavior

| Operation | Query semantics |
| --- | --- |
| `AnyAsync` | Tests whether the selected page contains any results. |
| `CountAsync` | Counts all matches as a `long`, ignoring ordering and paging. |
| `FirstAsync`, `FirstOrDefaultAsync` | Apply the filter and ordering, ignoring paging. |
| `SingleAsync`, `SingleOrDefaultAsync` | Check uniqueness across all matches, ignoring paging. Both throw for multiple matches. |
| `ToArrayAsync` | Filters, orders, pages and optionally projects. |
| `DistinctAsync` | Removes duplicates before applying offset and limit. |
| `MinAsync`, `MaxAsync` | Aggregate the selected page. Empty selections return `null` for numeric and string selectors. |

The `OrDefault` methods return `default` for an empty selection. Use them when absence is expected.

## Write rules

Use `IRepository<TEntity>` for writes. Load entities through the repository before updating them.

| Method | Behavior |
| --- | --- |
| `AddAsync`, `AddManyAsync` | Insert one or more new entities. If an insert fails, none of the batch is committed. |
| `UpdateAsync(entity, ct)` | Write all updatable properties, including unchanged values. This can overwrite concurrent changes. |
| `UpdateManyAsync` | Update a batch of tracked entities by key. If a key is missing, none of the updates are saved. |
| `DeleteAsync` | Require a predicate and exactly one match, ignoring paging. |
| `DeleteManyAsync` | Delete the filtered or paged selection. Use a predicate, a limit or a positive offset. |
| `DeleteAllAsync` | Delete every visible entity of this type. |

Supply a nonempty batch without null elements. Each entity in an update batch must have a distinct key.

## Conditional writes

Use the conditional overloads of `IRepository<TEntity>` when a write depends on the current state of the data. An insert condition applies to the collection. An update condition applies to the stored entity identified by its key.

### Conditional insert

Pass a condition over the visible entities to `AddAsync(entity, condition, ct)`. The method returns `true` if it inserts the entity. If the condition is false, it skips the insert and returns `false`.

**Example**

```csharp
var genre = new Genre("Fantasy");
var inserted = await genres.AddAsync(
    genre,
    existing => existing.All(g => g.GenreName != genre.GenreName),
    ct);

Console.WriteLine(inserted ? "Genre added." : "Genre already exists.");
```

### Conditional update

Use `UpdateAsync(entity, optimisticLockCondition, ct)` to prevent overwriting concurrent changes. The repository checks the key and the condition at write time. If no stored entity matches both, it throws `OptimisticLockException<TEntity>`. A successful update returns the number of affected entities.

**Example**

```csharp
var author = await authors.SingleAsync(a => a.AuthorId == id, ct);
author.UpdateName(firstName, lastName);

try
{
    await authors.UpdateAsync(author, a => a.Version == expectedVersion, ct);
}
catch (OptimisticLockException<Author>)
{
    return Results.Conflict("The author has changed. Reload and try again.");
}

return Results.Ok(author.Version);
```

For an explicit transaction, see [Transaction management](#transaction-management).

## Transaction management

Use `ITransactionManager` to group operations in a transaction. `BeginTransactionIfNotExistsAsync` reuses an active transaction. The caller that owns the transaction should commit it on success or roll it back on failure.

**Example**

```csharp
try
{
    await transaction.BeginTransactionIfNotExistsAsync(ct);
    var author = await repository.SingleAsync(a => a.AuthorId == id, ct);
    author.UpdateName(firstName, lastName);
    await repository.UpdateAsync(author, row => row.Version == expectedVersion, ct);
    await transaction.CommitTransactionIfExistsAsync(ct);
}
catch
{
    await transaction.RollbackTransactionIfExistsAsync();
    throw;
}
```

## Repository hooks

The [`IRepository<TEntity>`](src/RepoStack/IRepository.cs) contract defines two hooks for writes. The repository calls them as part of the operation.

### OnBeforeStateChangeAsync

The repository calls this hook before validating input, selecting entities for deletion or changing entity state. Inserts and updates pass the original inputs, which can contain null elements. Deletes and null batches pass an empty list.

### OnAfterStateChangeAsync

The repository calls this hook after a successful operation and passes the affected entities. A rejected conditional insert passes an empty list. A failed optimistic lock throws and skips this hook.

The hook can run before the transaction commits.

### Override repository hooks

If your adapter provides virtual hooks, override them in a derived repository and register it for `IRepository<TEntity>`. Use the before hook to validate inputs and the after hook to trigger side effects for the affected entities.

**Example**

```csharp
using Books.Domain;
using Microsoft.EntityFrameworkCore;
using MitMediator;
using RepoStack;
using RepoStack.EntityFrameworkCore;

public sealed class BookRepository(
    DbContext dbContext,
    ITransactionManager transactionManager,
    RepoStackOptions options,
    IMediator mediator)
    : EntityFrameworkCoreRepository<Book>(dbContext, transactionManager, options)
{
    public override ValueTask OnBeforeStateChangeAsync(
        IReadOnlyList<Book> books, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (books.Count > 100)
        {
            throw new ArgumentException("A batch can contain at most 100 books.", nameof(books));
        }

        return ValueTask.CompletedTask;
    }

    public override async ValueTask OnAfterStateChangeAsync(
        IReadOnlyList<Book> books, CancellationToken cancellationToken)
    {
        var events = books.SelectMany(book => book.DomainEvents).ToArray();

        // Clear pending events before a handler can trigger another write.
        foreach (var book in books)
        {
            book.ClearDomainEvents();
        }

        foreach (var domainEvent in events)
        {
            await mediator.PublishAsync((dynamic)domainEvent, cancellationToken);
        }
    }
}
```

**Registration**

```csharp
builder.Services.AddRepoStackEntityFrameworkCore();
builder.Services.AddTransient<IRepository<Book>, BookRepository>();
```

## Failure and retry

Catch `OptimisticLockException<TEntity>` for a specific entity type or `OptimisticLockException` to handle conflicts across types. Reload the current values and review the changes before retrying with a new version.

Use `RollbackTransactionIfExistsAsync()` to roll back a transaction you own. A rollback cannot undo earlier commits. Check the adapter's recovery rules before reusing a repository after a failure.

## Entity Framework Core adapter

Install the adapter in your infrastructure project. It references `RepoStack` transitively.

```sh
dotnet add package RepoStack.EntityFrameworkCore --prerelease
```

### Registration

Register the application context as `DbContext` and call `AddRepoStackEntityFrameworkCore()` to register the providers, repositories and transaction manager.

**Example**

```csharp
using Microsoft.EntityFrameworkCore;
using RepoStack;
using RepoStack.EntityFrameworkCore;

builder.Services.AddDbContext<DbContext, AppDbContext>(
    options => options.UseSqlite("Data Source=books.db"));
builder.Services.AddRepoStackEntityFrameworkCore();
```

Providers, repositories and the transaction manager in one scope use that same context. Await each operation before starting the next one. Use separate scopes for parallel work.

By default, each write saves immediately and RepoStack leaves transaction creation to EF Core. To start an explicit transaction automatically on the first write, replace the last registration line with

```csharp
builder.Services.AddRepoStackEntityFrameworkCore(
    startTransactionsBeforeAnyModification: true);
```

Each service container has its own immutable `RepoStackOptions`. Register the adapter once per container. Reads before the first write run outside this automatic transaction. To include those reads, call `BeginTransactionIfNotExistsAsync(ct)` before reading.

With automatic startup enabled, call `CommitTransactionIfExistsAsync(ct)` explicitly after the last write.

### Tracking and query execution

Providers use `AsNoTracking`. Load entities through `IRepository<TEntity>` in the current scope before updating them.

Ordered reads and paged deletes use ascending primary key order by default and to break ties in explicit sorts. For keyless types, specify a unique ordering when paging.

Projected `DistinctAsync` uses .NET equality and keeps the first occurrence of each value.

### Saving changes

- `SaveChangesAsync` can persist other pending changes on the shared context. Save new related entities explicitly.
- Conditional inserts require a serializable transaction. The adapter commits its own transaction unless automatic startup is enabled or a transaction is already active.
- Conditional updates check the key, concurrency tokens and predicate in one `ExecuteUpdateAsync` call. They bypass `SaveChanges` interceptors. Reload database-generated version tokens before reuse.
- Global query filters apply even to `DeleteAllAsync`.

### Failed contexts

If a RepoStack operation fails or is canceled, the adapter attempts rollback, clears tracking and blocks further RepoStack operations and `SaveChanges` on that context. Rollback remains available for cleanup.

Retry in a new scope with freshly loaded entities.

[Books Web API sample](samples/BooksWebApi)

[MIT license](LICENSE)
