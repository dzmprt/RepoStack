using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;
using RepoStack;
using Npgsql;
using RepoStack.PostgreSQL;
using RepoStack.SqlServer;
using TestAll.Web.Data;
using TestAll.Web.Models;

namespace TestAll.Web.Testing;

public sealed class RepositoryContractExercise
{
    private const string TestPrefix = "Contract-";

    public async Task<CustomDeleteResponse> RunMongoDbCustomDeleteAsync(
        IRepository<Book> repository,
        ITransactionManager transactions,
        CancellationToken cancellationToken)
    {
        await transactions.BeginTransactionIfNotExistsAsync(cancellationToken);
        try
        {
            await repository.AddManyAsync(
                [CreateBook(947, "Predicate match"), CreateBook(948, "Applied query match")],
                cancellationToken);
            var deleted = await repository.DeleteAsync(new AlternativeBookQuery(), cancellationToken);
            var remaining = await repository.ToArrayAsync(
                new Query<Book, int>(
                    book => book.Id >= 947 && book.Id <= 948,
                    book => book.Id,
                    [new QueryOrder<Book, int>(book => book.Id)]),
                cancellationToken);
            return new CustomDeleteResponse(deleted, remaining);
        }
        finally
        {
            await transactions.RollbackTransactionIfExistsAsync();
        }
    }

    public sealed record CustomDeleteResponse(int Deleted, int[] Remaining);

    public async Task<int[]> RunSqlServerSuffixCollationAsync(
        IProvider<Book> provider,
        IRepository<Book> repository,
        ITransactionManager transactions,
        CancellationToken cancellationToken)
    {
        var literalMatch = CreateBook(944, "Literal match");
        literalMatch.Subtitle = "prefix A\U0001F44D!%_[] ";
        var wildcardOnly = CreateBook(945, "Wildcard-only match");
        wildcardOnly.Subtitle = "prefix A\U0001F44D!xy[] ";
        var missingSpace = CreateBook(946, "Missing trailing space");
        missingSpace.Subtitle = "prefix A\U0001F44D!%_[]";

        await transactions.BeginTransactionIfNotExistsAsync(cancellationToken);
        try
        {
            await repository.AddManyAsync([literalMatch, wildcardOnly, missingSpace], cancellationToken);
            return await provider.ToArrayAsync(
                new Query<Book, int>(
                    book => book.Id >= 944 && book.Id <= 946 &&
                            book.Subtitle!.EndsWith("a\U0001F44D!%_[] "),
                    book => book.Id),
                cancellationToken);
        }
        finally
        {
            await transactions.RollbackTransactionIfExistsAsync();
        }
    }

    public async Task<int[]> RunPostgreSqlSuffixCollationAsync(
        IProvider<Book> provider,
        IRepository<Book> repository,
        ITransactionManager transactions,
        CancellationToken cancellationToken)
    {
        var equivalentSuffix = CreateBook(944, "Equivalent suffix");
        equivalentSuffix.Subtitle = "Cafe\u0301!%_";
        var wildcardOnly = CreateBook(945, "Wildcard-only match");
        wildcardOnly.Subtitle = "Cafe\u0301!xy";
        await transactions.BeginTransactionIfNotExistsAsync(cancellationToken);
        try
        {
            await repository.AddManyAsync([equivalentSuffix, wildcardOnly], cancellationToken);
            return await provider.ToArrayAsync(
                new Query<Book, int>(
                    book => book.Id >= 944 && book.Id <= 945 && book.Subtitle!.EndsWith("\u00C9!%_"),
                    book => book.Id),
                cancellationToken);
        }
        finally
        {
            await transactions.RollbackTransactionIfExistsAsync();
        }
    }

    public async Task<object> RunCustomQueryRegressionAsync(
        IProvider<Book> provider,
        IRepository<Book> repository,
        ITransactionManager transactions,
        CancellationToken cancellationToken,
        bool failAfterSeed = false,
        Action? cancelAfterSeed = null)
    {
        await transactions.BeginTransactionIfNotExistsAsync(cancellationToken);
        try
        {
            await repository.AddManyAsync(
                [
                    CreateBook(940, "Apply-query-keep"),
                    CreateBook(941, "Apply-query-delete")
                ],
                cancellationToken);
            if (failAfterSeed)
            {
                throw new InvalidOperationException(
                    "Simulated custom query regression failure.");
            }
            if (cancelAfterSeed is not null)
            {
                cancelAfterSeed();
                cancellationToken.ThrowIfCancellationRequested();
            }

            var query = new ApplyFilteredBookQuery(941);
            Ensure(
                await provider.CountAsync(query, cancellationToken) == 1,
                "Custom query filtering was ignored by CountAsync.");
            Ensure(
                (await provider.FirstAsync(query, cancellationToken)).Id == 941,
                "Custom query filtering was ignored by FirstAsync.");
            Ensure(
                await provider.SingleOrDefaultAsync(
                    new ApplyFilteredProjectedBookQuery(941),
                    cancellationToken) == 941,
                "Custom projected query filtering was ignored by SingleOrDefaultAsync.");
            Ensure(
                await provider.AnyAsync(new ApplyFilteredProjectedBookQuery(941), cancellationToken) &&
                !await provider.AnyAsync(new ApplyFilteredProjectedBookQuery(-1), cancellationToken),
                "Custom projected query filtering was ignored by AnyAsync.");
            Ensure(
                await repository.DeleteManyAsync(query, cancellationToken) == 1,
                "Custom query filtering was ignored by DeleteManyAsync.");
            Ensure(
                await provider.AnyAsync(book => book.Id == 940, cancellationToken),
                "Custom query deletion removed an unrelated entity.");
        }
        finally
        {
            await transactions.RollbackTransactionIfExistsAsync();
        }

        return new { Status = "Custom query regression passed." };
    }

    public async Task<object> RunCustomQueryPaginationRegressionAsync(
        IProvider<Book> provider,
        IRepository<Book> repository,
        ITransactionManager transactions,
        CancellationToken cancellationToken,
        Action? cancelAfterSeed = null)
    {
        await transactions.BeginTransactionIfNotExistsAsync(cancellationToken);
        try
        {
            await repository.AddManyAsync(
                [
                    CreateBook(950, "Paged-query-1"),
                    CreateBook(951, "Paged-query-2"),
                    CreateBook(952, "Paged-query-3")
                ],
                cancellationToken);
            if (cancelAfterSeed is not null)
            {
                cancelAfterSeed();
                cancellationToken.ThrowIfCancellationRequested();
            }

            Ensure(
                (await provider.FirstAsync(
                    new PagedCustomBookQuery(950),
                    cancellationToken)).Id == 950,
                "FirstAsync applied custom query pagination.");
            Ensure(
                await provider.FirstAsync(
                    new PagedCustomProjectedBookQuery(950),
                    cancellationToken) == 950,
                "Projected FirstAsync applied custom query pagination.");
            Ensure(
                await provider.CountAsync(
                    new PagedCustomBookQuery(950),
                    cancellationToken) == 2,
                "CountAsync applied custom query pagination.");
            Ensure(
                await provider.CountAsync(
                    new PagedCustomProjectedBookQuery(950),
                    cancellationToken) == 2,
                "Projected CountAsync applied custom query pagination.");
            await EnsureThrowsAsync(
                () => provider.SingleAsync(
                    new PagedCustomBookQuery(950),
                    cancellationToken).AsTask(),
                "SingleAsync applied custom query pagination.");
            await EnsureThrowsAsync(
                () => provider.SingleAsync(
                    new PagedCustomProjectedBookQuery(950),
                    cancellationToken).AsTask(),
                "Projected SingleAsync applied custom query pagination.");
        }
        finally
        {
            await transactions.RollbackTransactionIfExistsAsync();
        }

        return new { Status = "Custom query pagination regression passed." };
    }

    public async Task<object> RunPostgreSqlIdentityRegressionsAsync(
        NpgsqlDataSource dataSource,
        bool quotedTable,
        CancellationToken cancellationToken)
    {
        await using var session = new PostgreSqlSession(dataSource);
        var transactions = new PostgreSQLTransactionManager(session);
        var repository = new BasePostgreSQLRepository<GeneratedBook>(
            new PostgreSqlOptions
            {
                SchemaNameResolver = _ => "public",
                TableNameResolver = _ => quotedTable ? "Generated Books" : "generated_books"
            },
            session,
            transactions);
        await repository.DeleteManyAsync(new Query<GeneratedBook>(), cancellationToken);

        try
        {
            await using (var insert = dataSource.CreateCommand(quotedTable
                ? """INSERT INTO "Generated Books" (id, title) VALUES (42, 'Explicit')"""
                : "INSERT INTO generated_books (id, title) VALUES (42, 'Explicit')"))
            {
                await insert.ExecuteNonQueryAsync(cancellationToken);
            }
            var unchanged = new GeneratedBook { Id = 42, Title = "Explicit" };
            Ensure(
                await repository.UpsertAsync(unchanged, cancellationToken) == 0,
                "An unchanged explicit upsert unexpectedly modified a row.");
            var generated = new GeneratedBook { Title = "Generated" };
            await repository.AddAsync(generated, cancellationToken);

            Ensure(generated.Id > 42, "Explicit upsert did not advance the identity sequence.");
            await repository.DeleteAsync(
                new Query<GeneratedBook>(book => book.Id == generated.Id),
                cancellationToken);
            await repository.UpsertAsync(unchanged, cancellationToken);
            var next = new GeneratedBook { Title = "Next" };
            await repository.AddAsync(next, cancellationToken);
            Ensure(next.Id > generated.Id, "Explicit upsert rewound the identity sequence after a delete.");
            return new { Status = "PostgreSQL identity regression passed." };
        }
        finally
        {
            await repository.DeleteManyAsync(
                new Query<GeneratedBook>(),
                CancellationToken.None);
        }
    }

    public async Task<int> RunSqlServerOrderedDeleteAsync(
        IRepository<Book> repository,
        ITransactionManager transactions,
        CancellationToken cancellationToken)
    {
        await transactions.BeginTransactionIfNotExistsAsync(cancellationToken);
        try
        {
            await repository.AddManyAsync(
                [CreateBook(970, "Delete"), CreateBook(971, "Delete"), CreateBook(972, "Keep")],
                cancellationToken);
            var deleted = await repository.DeleteManyAsync(
                new Query<Book>(
                    book => book.Id == 970 || book.Id == 971,
                    [new QueryOrder<Book, int>(book => book.Id, descending: true)]),
                cancellationToken);
            Ensure(!await repository.AnyAsync(
                book => book.Id == 970 || book.Id == 971, cancellationToken),
                "The ordered delete left matching rows behind.");
            Ensure(await repository.AnyAsync(book => book.Id == 972, cancellationToken),
                "The ordered delete removed a nonmatching row.");
            return deleted;
        }
        finally
        {
            await transactions.RollbackTransactionIfExistsAsync();
        }
    }

    public Task<int> RunSqlServerExplicitKeyAsync(
        SqlServerSession session, CancellationToken cancellationToken)
    {
        var transactions = new SqlServerTransactionManager(session);
        return RunExplicitKeyAsync(
            new BaseSqlServerRepository<ExplicitKeyBook>(new SqlServerOptions(), session, transactions),
            transactions, cancellationToken);
    }

    public Task<int> RunPostgreSqlExplicitKeyAsync(
        PostgreSqlSession session, CancellationToken cancellationToken)
    {
        var transactions = new PostgreSQLTransactionManager(session);
        return RunExplicitKeyAsync(
            new BasePostgreSQLRepository<ExplicitKeyBook>(new PostgreSqlOptions(), session, transactions),
            transactions, cancellationToken);
    }

    private static async Task<int> RunExplicitKeyAsync(
        IRepository<ExplicitKeyBook> repository,
        ITransactionManager transactions,
        CancellationToken cancellationToken)
    {
        var book = new ExplicitKeyBook { Code = 42, Id = 20, SelectLabel = 10 };
        await transactions.BeginTransactionIfNotExistsAsync(cancellationToken);
        try
        {
            await repository.AddAsync(book, cancellationToken);
            book.Id = 30;
            var affected = await repository.UpdateAsync(book, cancellationToken);
            Ensure(affected == 1, $"The explicit-key update affected {affected} rows.");

            var saved = await repository.SingleAsync(
                new Query<ExplicitKeyBook>(item => item.Code == 42), cancellationToken);
            return saved.Id;
        }
        finally
        {
            await transactions.RollbackTransactionIfExistsAsync();
        }
    }

    [Table("quoted_books", Schema = "dbo")]
    private sealed class ExplicitKeyBook
    {
        [Key]
        [Column("Id")]
        public int Code { get; set; }

        [Column("row_number")]
        public int Id { get; set; }

        [Column("SELECT label")]
        public int SelectLabel { get; set; }
    }

    public async Task<object> RunSqlServerQuotedDistinctRegressionAsync(
        SqlServerSession session,
        CancellationToken cancellationToken,
        bool failAfterInsert = false,
        Action? cancelAfterInsert = null,
        bool unordered = false)
    {
        var transactions = new SqlServerTransactionManager(session);
        var options = new SqlServerOptions();
        var repository = new BaseSqlServerRepository<QuotedBook>(
            options,
            session,
            transactions);
        var provider = new BaseSqlServerProvider<QuotedBook>(options, session);
        return await RunQuotedDistinctRegressionAsync(
            provider, repository, cancellationToken, failAfterInsert, cancelAfterInsert, unordered);
    }

    public Task<object> RunPostgreSqlQuotedDistinctRegressionAsync(
        PostgreSqlSession session,
        CancellationToken cancellationToken)
    {
        var options = new PostgreSqlOptions();
        return RunQuotedDistinctRegressionAsync(
            new BasePostgreSQLProvider<QuotedBook>(options, session),
            new BasePostgreSQLRepository<QuotedBook>(options, session, new PostgreSQLTransactionManager(session)),
            cancellationToken);
    }

    private static async Task<object> RunQuotedDistinctRegressionAsync(
        IProvider<QuotedBook> provider,
        IRepository<QuotedBook> repository,
        CancellationToken cancellationToken,
        bool failAfterInsert = false,
        Action? cancelAfterInsert = null,
        bool unordered = false)
    {
        try
        {
            await repository.AddManyAsync(
                [
                    new QuotedBook { Id = 1, SelectLabel = 10, RowNumber = 20 },
                    new QuotedBook { Id = 2, SelectLabel = 10, RowNumber = 30 }
                ],
                cancellationToken);
            if (cancelAfterInsert is not null)
            {
                cancelAfterInsert();
                cancellationToken.ThrowIfCancellationRequested();
            }
            if (failAfterInsert)
            {
                throw new InvalidOperationException(
                    "Simulated SQL Server regression failure.");
            }

            if (unordered)
            {
                var values = await provider.DistinctAsync(
                    new Query<QuotedBook, DistinctProjection>(
                        null,
                        item => new DistinctProjection(item.SelectLabel + 1, item.SelectLabel, item.SelectLabel),
                        limit: 2), cancellationToken);
                Ensure(values is [{ Computed: 11, Original: 10, Repeated: 10 }],
                    "Unordered distinct projection failed.");
            }
            else
            {
                var result = await provider.DistinctAsync(
                    new Query<QuotedBook>(
                        orderings: [new QueryOrder<QuotedBook, int>(item => item.Id, descending: true)],
                        limit: 1),
                    cancellationToken);
                Ensure(result is [{ Id: 2, SelectLabel: 10, RowNumber: 30 }], "Quoted ordered distinct failed.");
                var unorderedPage = await provider.DistinctAsync(
                    new Query<QuotedBook>(item => item.Id == 1, limit: 1), cancellationToken);
                Ensure(unorderedPage is [{ Id: 1, SelectLabel: 10, RowNumber: 20 }],
                    "Unordered distinct entity pagination failed.");
            }
        }
        finally
        {
            await repository.DeleteManyAsync(
                new Query<QuotedBook>(),
                CancellationToken.None);
        }

        return new { Status = "Quoted distinct regression passed." };
    }

    private sealed record DistinctProjection(int Computed, int Original, int Repeated);

    public async Task<object> RunWhitespaceSemanticsRegressionAsync(
        IProvider<Book> provider,
        IRepository<Book> repository,
        ITransactionManager transactions,
        CancellationToken cancellationToken,
        Action? cancelAfterSeed = null)
    {
        const int id = 960;
        await transactions.BeginTransactionIfNotExistsAsync(cancellationToken);
        try
        {
            await repository.AddAsync(CreateBook(id, "Temporary"), cancellationToken);
            if (cancelAfterSeed is not null)
            {
                cancelAfterSeed();
                cancellationToken.ThrowIfCancellationRequested();
            }
            var book = await repository.SingleAsync(
                entity => entity.Id == id,
                cancellationToken);
            book.Title = "\t";
            await repository.UpdateAsync(book, cancellationToken);

            Ensure(
                await provider.AnyAsync(
                    new Query<Book>(
                        entity =>
                            entity.Id == id &&
                            string.IsNullOrWhiteSpace(entity.Title)),
                    cancellationToken),
                "string.IsNullOrWhiteSpace did not match a tab-only value.");
        }
        finally
        {
            await transactions.RollbackTransactionIfExistsAsync();
        }

        return new { Status = "Whitespace semantics regression passed." };
    }

    public async Task<object> RunEfCoreRollbackRegressionAsync(
        IRepository<Book> repository,
        ITransactionManager transactions,
        CancellationToken cancellationToken)
    {
        var original = await repository.SingleAsync(
            book => book.Id == 1,
            cancellationToken);
        var originalTitle = original.Title;
        await transactions.BeginTransactionIfNotExistsAsync(cancellationToken);
        original.Title = $"{TestPrefix}Rolled-back";
        await repository.UpdateAsync(original, cancellationToken);
        await transactions.RollbackTransactionIfExistsAsync();

        var reloaded = await repository.SingleAsync(
            book => book.Id == 1,
            cancellationToken);
        Ensure(
            reloaded.Title == originalTitle,
            "EF Core rollback left stale tracked state.");

        return new { Status = "EF Core rollback regression passed." };
    }

    public async Task<EfCoreDeleteDatabaseMatchesResponse> RunEfCoreDeleteDatabaseMatchesAsync(
        IRepository<Book> repository,
        ITransactionManager transactions,
        CancellationToken cancellationToken)
    {
        const int id = 933;
        const string pattern = "mixed case";
        await transactions.BeginTransactionIfNotExistsAsync(cancellationToken);
        try
        {
            var book = CreateBook(id, "collation");
            book.Title = "Mixed Case";
            await repository.AddAsync(book, cancellationToken);
            var deleted = await repository.DeleteManyAsync(
                new Query<Book>(entity => entity.Id == id && EF.Functions.ILike(entity.Title, pattern)),
                cancellationToken);
            await repository.AddAsync(CreateBook(id, "Replacement"), cancellationToken);
            return new EfCoreDeleteDatabaseMatchesResponse(deleted, "EF Core database matching passed.");
        }
        finally
        {
            await transactions.RollbackTransactionIfExistsAsync();
        }
    }

    /// <summary>Affected-row count and status of the tracked bulk-delete exercise.</summary>
    public sealed record EfCoreDeleteDatabaseMatchesResponse(int Deleted, string Status);

    public async Task<object> RunEfCoreRegressionsAsync(
        IProvider<Book> provider,
        IRepository<Book> repository,
        CancellationToken cancellationToken)
    {
        await repository.AddManyAsync(
            [
                CreateBook(930, "Apply-query-keep"),
                CreateBook(931, "Apply-query-delete")
            ],
            cancellationToken);
        var customQuery = new ApplyFilteredBookQuery(931);
        Ensure(
            await provider.CountAsync(customQuery, cancellationToken) == 1,
            "Custom query filtering was ignored by CountAsync.");
        Ensure(
            await repository.DeleteManyAsync(customQuery, cancellationToken) == 1,
            "Custom query filtering was ignored by DeleteManyAsync.");
        Ensure(
            await provider.AnyAsync(book => book.Id == 930, cancellationToken),
            "DeleteManyAsync removed an unrelated entity.");

        var tracked = await repository.SingleAsync(
            book => book.Id == 930,
            cancellationToken);
        await repository.DeleteManyAsync(
            new Query<Book>(book => book.Id == tracked.Id),
            cancellationToken);
        await repository.AddAsync(
            CreateBook(930, "Replacement"),
            cancellationToken);
        Ensure(
            (await provider.SingleAsync(
                book => book.Id == 930,
                cancellationToken)).Title == $"{TestPrefix}Replacement",
            "Successful bulk deletion left a stale tracked entity.");

        var changed = await repository.SingleAsync(
            book => book.Id == 1,
            cancellationToken);
        var originalTitle = changed.Title;
        changed.Title = $"{TestPrefix}Must-not-leak";
        await EnsureThrowsAsync(
            () => repository.UpdateManyAsync(
                [
                    CreateBook(2, "Update-before-failure"),
                    CreateBook(999, "Missing")
                ],
                cancellationToken).AsTask(),
            "A batch update with a missing entity did not fail.",
            requireSingleError: false);
        Ensure(
            changed.Title == $"{TestPrefix}Must-not-leak",
            "A failed mutation discarded an unrelated tracked change.");
        await repository.AddAsync(CreateBook(932, "After-failed-batch"), cancellationToken);
        Ensure(
            (await repository.SingleAsync(
                book => book.Id == 1,
                cancellationToken)).Title == $"{TestPrefix}Must-not-leak",
            "A later valid mutation did not persist the preserved tracked change.");

        changed.Title = originalTitle;
        await repository.UpdateAsync(changed, cancellationToken);

        await repository.DeleteManyAsync(
            new Query<Book>(book => book.Id >= 930 && book.Id <= 932),
            cancellationToken);
        return new { Status = "EF Core regressions passed." };
    }

    public async Task<object> RunCancelledAddIsolationAsync(
        IProvider<Book> provider,
        IRepository<Book> repository,
        ITransactionManager transactions,
        CancellationToken cancellationToken)
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        await EnsureThrowsAsync(
            () => repository.AddAsync(
                CreateBook(920, "Cancelled"),
                cancellation.Token).AsTask(),
            "Cancelled AddAsync did not throw.",
            requireSingleError: false);
        await EnsureThrowsAsync(
            () => repository.AddManyAsync(
                [
                    CreateBook(922, "Cancelled-many-1"),
                    CreateBook(923, "Cancelled-many-2")
                ],
                cancellation.Token).AsTask(),
            "Cancelled AddManyAsync did not throw.",
            requireSingleError: false);
        var original = await repository.SingleAsync(book => book.Id == 1, CancellationToken.None);
        original.Title = $"{TestPrefix}Cancelled-update";
        var cancelledTitle = original.Title;
        await EnsureThrowsAsync(
            () => repository.UpdateAsync(original, cancellation.Token).AsTask(),
            "Cancelled UpdateAsync did not throw.",
            requireSingleError: false);

        await repository.AddAsync(
            CreateBook(921, "After-cancellation"),
            cancellationToken);
        var cancelledWasPersisted = await provider.AnyAsync(
            book => book.Id == 920,
            cancellationToken);
        var acceptedWasPersisted = await provider.AnyAsync(
            book => book.Id == 921,
            cancellationToken);
        var cancelledBatchWasPersisted = await provider.AnyAsync(
            book => book.Id == 922 || book.Id == 923,
            cancellationToken);
        var cancelledUpdateWasPersisted = (await provider.SingleAsync(
            book => book.Id == 1,
            cancellationToken)).Title == cancelledTitle;

        original.Title = "1984";
        await repository.UpdateAsync(original, cancellationToken);
        await transactions.BeginTransactionIfNotExistsAsync(cancellationToken);
        try
        {
            await repository.DeleteManyAsync(
                new Query<Book>(book => book.Id >= 920 && book.Id <= 923),
                cancellationToken);
            await transactions.CommitTransactionIfExistsAsync(cancellationToken);
        }
        finally
        {
            await transactions.RollbackTransactionIfExistsAsync();
        }

        Ensure(!cancelledWasPersisted, "A cancelled entity was persisted by a later AddAsync.");
        Ensure(
            !cancelledBatchWasPersisted,
            "Cancelled AddManyAsync entities were persisted by a later AddAsync.");
        Ensure(
            !cancelledUpdateWasPersisted,
            "A cancelled update was persisted by a later AddAsync.");
        Ensure(acceptedWasPersisted, "The entity added after cancellation was not persisted.");
        return new { Status = "Cancelled mutation isolation passed." };
    }

    public async Task<object> RunAsync(
        IProvider<Book> provider,
        IRepository<Book> repository,
        ITransactionManager transactions,
        CancellationToken cancellationToken)
    {
        var titleOrder = new QueryOrder<Book, string>(book => book.Title);
        var idOrder = new QueryOrder<Book, int>(book => book.Id);
        var descendingYearOrder = new QueryOrder<Book, int>(book => book.Year, descending: true);
        var projection = new Query<Book, string>(
            book => book.Pages >= 300,
            book => book.Title,
            [titleOrder],
            limit: 2);
        var filtered = new Query<Book>(
            book => book.Genre == "Science Fiction",
            [titleOrder, descendingYearOrder],
            limit: 2,
            offset: 0);

        var providerResults = new
        {
            Projected = await provider.ToArrayAsync(projection, cancellationToken),
            Parameters = await provider.ToArrayAsync(
                book => book.Price > 0,
                [idOrder],
                3,
                1,
                cancellationToken),
            Query = await provider.ToArrayAsync(filtered, cancellationToken),
            All = await provider.ToArrayAsync(cancellationToken),
            Distinct = await provider.DistinctAsync(
                new Query<Book>(book => book.AuthorId == 1),
                cancellationToken),
            DistinctProjected = await provider.DistinctAsync(
                new Query<Book, string>(null, book => book.Genre),
                cancellationToken),
            DistinctOrderedProjected = await provider.DistinctAsync(
                new Query<Book, string>(
                    null,
                    book => book.Genre,
                    [new QueryOrder<Book, int>(book => book.Year, descending: true)]),
                cancellationToken),
            FirstProjectedOrDefault = await provider.FirstOrDefaultAsync(
                projection,
                cancellationToken),
            FirstProjected = await provider.FirstAsync(projection, cancellationToken),
            FirstPredicateOrDefault = await provider.FirstOrDefaultAsync(
                book => book.Year == 1949,
                cancellationToken),
            FirstPredicate = await provider.FirstAsync(book => book.Year == 1949, cancellationToken),
            FirstParametersOrDefault = await provider.FirstOrDefaultAsync(
                book => book.Pages > 0,
                [titleOrder],
                1,
                0,
                cancellationToken),
            FirstParameters = await provider.FirstAsync(
                book => book.Pages > 0,
                [titleOrder],
                1,
                0,
                cancellationToken),
            FirstQueryOrDefault = await provider.FirstOrDefaultAsync(filtered, cancellationToken),
            FirstQuery = await provider.FirstAsync(filtered, cancellationToken),
            FirstOrDefault = await provider.FirstOrDefaultAsync(cancellationToken),
            First = await provider.FirstAsync(cancellationToken),
            FirstIgnoresPagination = await provider.FirstAsync(
                new Query<Book>(
                    null,
                    [idOrder],
                    limit: 1,
                    offset: 5),
                cancellationToken),
            FirstProjectedIgnoresPagination = await provider.FirstAsync(
                new Query<Book, string>(
                    null,
                    book => book.Title,
                    [idOrder],
                    limit: 1,
                    offset: 5),
                cancellationToken),
            SingleProjectedOrDefault = await provider.SingleOrDefaultAsync(
                new Query<Book, string>(book => book.Year == 1949, book => book.Title),
                cancellationToken),
            SinglePredicateOrDefault = await provider.SingleOrDefaultAsync(
                book => book.Year == 1949,
                cancellationToken),
            SingleParametersOrDefault = await provider.SingleOrDefaultAsync(
                book => book.Year == 1949,
                [titleOrder],
                1,
                0,
                cancellationToken),
            SingleQueryOrDefault = await provider.SingleOrDefaultAsync(
                new Query<Book>(book => book.Year == 1949),
                cancellationToken),
            SingleIgnoresPagination = await provider.SingleAsync(
                new Query<Book>(
                    book => book.Year == 1949,
                    [titleOrder],
                    limit: 1,
                    offset: 5),
                cancellationToken),
            SingleProjectedIgnoresPagination = await provider.SingleAsync(
                new Query<Book, string>(
                    book => book.Year == 1949,
                    book => book.Title,
                    [titleOrder],
                    limit: 1,
                    offset: 5),
                cancellationToken),
            SingleProjected = await provider.SingleAsync(
                new Query<Book, string>(book => book.Year == 1949, book => book.Title),
                cancellationToken),
            SinglePredicate = await provider.SingleAsync(book => book.Year == 1949, cancellationToken),
            SingleQuery = await provider.SingleAsync(
                new Query<Book>(book => book.Year == 1949),
                cancellationToken),
            CountQuery = await provider.CountAsync(filtered, cancellationToken),
            CountPredicate = await provider.CountAsync(book => book.Year > 1900, cancellationToken),
            CountAll = await provider.CountAsync(cancellationToken),
            CountProjected = await provider.CountAsync(projection, cancellationToken),
            CountProjectedWithoutSelector = await provider.CountAsync(
                new Query<Book, string>(
                    book => book.Pages >= 300,
                    book => FailProjection(book)),
                cancellationToken),
            AnyQuery = await provider.AnyAsync(filtered, cancellationToken),
            AnyPredicate = await provider.AnyAsync(book => book.Year == 1949, cancellationToken),
            AnyProjected = await provider.AnyAsync(projection, cancellationToken),
            AnyProjectedWithoutSelector = await provider.AnyAsync(
                new Query<Book, string>(
                    book => book.Year == 1949,
                    book => FailProjection(book)),
                cancellationToken),
            AnyAll = await provider.AnyAsync(cancellationToken),
            MinLongQuery = await provider.MinAsync(book => book.Pages, filtered, cancellationToken),
            MinLongAll = await provider.MinAsync(book => book.Pages, cancellationToken),
            MinStringQuery = await provider.MinAsync(book => book.Title, filtered, cancellationToken),
            MinStringAll = await provider.MinAsync(book => book.Title, cancellationToken),
            MaxLongQuery = await provider.MaxAsync(book => book.Pages, filtered, cancellationToken),
            MaxLongAll = await provider.MaxAsync(book => book.Pages, cancellationToken),
            MaxStringQuery = await provider.MaxAsync(book => book.Title, filtered, cancellationToken),
            MaxStringAll = await provider.MaxAsync(book => book.Title, cancellationToken)
        };

        EnsureSequence(
            providerResults.Projected,
            ["1984", "The Dispossessed"],
            "Projected ToArrayAsync returned unexpected rows.");
        EnsureSequence(
            providerResults.Parameters.Select(book => book.Id),
            [2, 3, 4],
            "ToArrayAsync ordering or pagination returned unexpected rows.");
        EnsureSequence(
            providerResults.Query.Select(book => book.Id),
            [4, 6],
            "Query ordering returned unexpected rows.");
        EnsureSequence(
            providerResults.All.Select(book => book.Id).Order(),
            [1, 2, 3, 4, 5, 6],
            "Unfiltered ToArrayAsync returned unexpected rows.");
        EnsureSequence(
            providerResults.Distinct.Select(book => book.Id).Order(),
            [1, 2],
            "DistinctAsync returned unexpected entities.");
        EnsureSequence(
            providerResults.DistinctProjected.Order(),
            ["Dystopian", "Fantasy", "Gothic", "Satire", "Science Fiction"],
            "Distinct projection failed.");
        EnsureSequence(
            providerResults.DistinctOrderedProjected,
            ["Science Fiction", "Fantasy", "Dystopian", "Satire", "Gothic"],
            "Distinct projection with ordering failed.");
        Ensure(
            providerResults.FirstProjectedOrDefault == "1984" &&
            providerResults.FirstProjected == "1984" &&
            providerResults.FirstPredicateOrDefault?.Id == 1 &&
            providerResults.FirstPredicate.Id == 1 &&
            providerResults.FirstParametersOrDefault?.Id == 1 &&
            providerResults.FirstParameters.Id == 1 &&
            providerResults.FirstQueryOrDefault?.Id == 4 &&
            providerResults.FirstQuery.Id == 4 &&
            providerResults.FirstIgnoresPagination.Id == 1 &&
            providerResults.FirstProjectedIgnoresPagination == "1984",
            "First operations returned unexpected values.");
        Ensure(
            providerResults.SingleProjectedOrDefault == "1984" &&
            providerResults.SinglePredicateOrDefault?.Id == 1 &&
            providerResults.SingleParametersOrDefault?.Id == 1 &&
            providerResults.SingleQueryOrDefault?.Id == 1 &&
            providerResults.SingleProjected == "1984" &&
            providerResults.SinglePredicate.Id == 1 &&
            providerResults.SingleQuery.Id == 1 &&
            providerResults.SingleIgnoresPagination.Id == 1 &&
            providerResults.SingleProjectedIgnoresPagination == "1984",
            "Single operations returned unexpected values.");
        await EnsureThrowsAsync(
            () => provider.SingleOrDefaultAsync(
                new Query<Book>(
                    null,
                    [idOrder],
                    limit: 1,
                    offset: 0),
                cancellationToken).AsTask(),
            "SingleOrDefaultAsync unexpectedly applied limit.");
        Ensure(
            providerResults.CountQuery == 2 &&
            providerResults.CountPredicate == 5 &&
            providerResults.CountAll == 6 &&
            providerResults.CountProjected == 3 &&
            providerResults.CountProjectedWithoutSelector == 3,
            "Count operations returned unexpected values.");
        Ensure(
            providerResults.AnyQuery &&
            providerResults.AnyPredicate &&
            providerResults.AnyProjected &&
            providerResults.AnyProjectedWithoutSelector &&
            providerResults.AnyAll,
            "AnyAsync returned false for a matching query.");
        Ensure(
            providerResults.MinLongQuery == 304 &&
            providerResults.MinLongAll == 112 &&
            providerResults.MinStringQuery == "The Dispossessed" &&
            providerResults.MinStringAll == "1984" &&
            providerResults.MaxLongQuery == 387 &&
            providerResults.MaxLongAll == 387 &&
            providerResults.MaxStringQuery == "The Left Hand of Darkness" &&
            providerResults.MaxStringAll == "The Left Hand of Darkness",
            "Aggregate operations returned unexpected values.");

        await TestNoArgumentSingleOperationsAsync(provider, repository, transactions, cancellationToken);
        var mutations = await TestRepositoryOperationsAsync(repository, transactions, cancellationToken);

        return new
        {
            Reads = providerResults,
            Mutations = mutations,
            Status = "All RepoStack provider and repository abstraction methods passed."
        };
    }

    private async Task<object> TestNoArgumentSingleOperationsAsync(
        IProvider<Book> provider,
        IRepository<Book> repository,
        ITransactionManager transactions,
        CancellationToken cancellationToken)
    {
        await transactions.BeginTransactionIfNotExistsAsync(cancellationToken);
        Ensure(transactions.IsTransactionStarted, "Transaction did not start.");

        await repository.DeleteManyAsync(new Query<Book>(), cancellationToken);
        await repository.AddAsync(CreateBook(900, "Single"), cancellationToken);
        await transactions.CommitTransactionIfExistsAsync(cancellationToken);
        Ensure(!transactions.IsTransactionStarted, "Transaction was not committed.");

        var singleOrDefault = await provider.SingleOrDefaultAsync(cancellationToken);
        var single = await provider.SingleAsync(cancellationToken);
        Ensure(singleOrDefault?.Id == 900 && single.Id == 900, "No-argument Single methods failed.");

        await transactions.BeginTransactionIfNotExistsAsync(cancellationToken);
        await repository.DeleteManyAsync(new Query<Book>(), cancellationToken);
        await transactions.RollbackTransactionIfExistsAsync();
        Ensure(!transactions.IsTransactionStarted, "Transaction was not rolled back.");
        Ensure(await provider.AnyAsync(cancellationToken), "Rollback removed the single row.");

        await transactions.BeginTransactionIfNotExistsAsync(cancellationToken);
        await repository.DeleteManyAsync(new Query<Book>(), cancellationToken);
        await repository.AddManyAsync(BookSeeds.Create(), cancellationToken);
        await transactions.CommitTransactionIfExistsAsync(cancellationToken);

        return new { singleOrDefault, single };
    }

    private async Task<object> TestRepositoryOperationsAsync(
        IRepository<Book> repository,
        ITransactionManager transactions,
        CancellationToken cancellationToken)
    {
        await transactions.BeginTransactionIfNotExistsAsync(cancellationToken);

        await repository.AddAsync(CreateBook(910, "Add"), cancellationToken);
        await repository.AddManyAsync(
            [CreateBook(911, "AddMany-1"), CreateBook(912, "AddMany-2")],
            cancellationToken);
        await transactions.CommitTransactionIfExistsAsync(cancellationToken);
        Ensure(!transactions.IsTransactionStarted, "Transaction was not committed after inserts.");

        var updated = await repository.SingleAsync(book => book.Id == 910, cancellationToken);
        updated.Title = $"{TestPrefix}Update";
        var updatedCount = await repository.UpdateAsync(updated, cancellationToken);
        Ensure(updatedCount == 1, "UpdateAsync returned an unexpected affected-row count.");
        var unchangedCount = await repository.UpdateAsync(updated, cancellationToken);
        Ensure(unchangedCount == 0, "Unchanged UpdateAsync returned an unexpected affected-row count.");

        var firstMany = await repository.SingleAsync(book => book.Id == 911, cancellationToken);
        var secondMany = await repository.SingleAsync(book => book.Id == 912, cancellationToken);
        firstMany.Price = 21.00m;
        secondMany.Price = 22.00m;
        await transactions.BeginTransactionIfNotExistsAsync(cancellationToken);
        var updatedManyCount = await repository.UpdateManyAsync([firstMany, secondMany], cancellationToken);
        Ensure(updatedManyCount == 2, "UpdateManyAsync returned an unexpected affected-row count.");

        updated.Title = $"{TestPrefix}Upsert-existing";
        var upsertCount = await repository.UpsertAsync(updated, cancellationToken);
        Ensure(upsertCount == 1, "UpsertAsync returned an unexpected affected-row count.");
        var unchangedUpsertCount = await repository.UpsertAsync(updated, cancellationToken);
        Ensure(unchangedUpsertCount == 0, "Unchanged UpsertAsync returned an unexpected affected-row count.");
        updated.Title = $"{TestPrefix}UpsertMany-existing";
        var upsertManyCount = await repository.UpsertManyAsync(
            [CreateBook(913, "UpsertMany-new"), updated],
            cancellationToken);
        Ensure(upsertManyCount == 2, "UpsertManyAsync returned an unexpected affected-row count.");

        var deletedCount = await repository.DeleteAsync(
            new Query<Book>(book => book.Id == 912),
            cancellationToken);
        Ensure(deletedCount == 1, "DeleteAsync returned an unexpected affected-row count.");
        var deletedManyCount = await repository.DeleteManyAsync(
            new Query<Book>(book => book.Id == 911 || book.Id == 913),
            cancellationToken);
        Ensure(deletedManyCount == 2, "DeleteManyAsync returned an unexpected affected-row count.");

        await transactions.CommitTransactionIfExistsAsync(cancellationToken);
        Ensure(!transactions.IsTransactionStarted, "Transaction was not committed.");
        var persisted = await repository.FirstAsync(book => book.Id == 910, cancellationToken);
        Ensure(
            persisted.Title == $"{TestPrefix}UpsertMany-existing",
            "Committed upsert did not persist the expected value.");
        Ensure(
            !await repository.AnyAsync(
                book => book.Id == 911 || book.Id == 912 || book.Id == 913,
                cancellationToken),
            "Deleted entities are still present.");

        await transactions.BeginTransactionIfNotExistsAsync(cancellationToken);
        await repository.DeleteManyAsync(
            new Query<Book>(book => book.Id == 910),
            cancellationToken);
        await transactions.RollbackTransactionIfExistsAsync();
        Ensure(!transactions.IsTransactionStarted, "Rollback left a transaction active.");
        Ensure(await repository.AnyAsync(book => book.Id == 910, cancellationToken), "Rollback did not restore the row.");

        var reAddQuery = new Query<Book>(book => book.Id == 914);
        var replacement = CreateBook(914, "Upsert-delete-add");
        bool replacementPersisted;
        try
        {
            await transactions.BeginTransactionIfNotExistsAsync(cancellationToken);
            await repository.UpsertAsync(CreateBook(914, "Temporary"), cancellationToken);
            Ensure(await repository.DeleteAsync(reAddQuery, cancellationToken) == 1,
                "Could not delete the entity created by upsert within the transaction.");
            await repository.AddAsync(replacement, cancellationToken);
            await transactions.CommitTransactionIfExistsAsync(cancellationToken);
            replacementPersisted =
                (await repository.SingleAsync(reAddQuery, cancellationToken)).Title == replacement.Title;
        }
        finally
        {
            await transactions.RollbackTransactionIfExistsAsync();
            await transactions.BeginTransactionIfNotExistsAsync(CancellationToken.None);
            await repository.DeleteManyAsync(
                new Query<Book>(book => book.Id >= 910),
                CancellationToken.None);
            await transactions.CommitTransactionIfExistsAsync(CancellationToken.None);
        }

        return new
        {
            updatedCount,
            unchangedCount,
            updatedManyCount,
            upsertCount,
            unchangedUpsertCount,
            upsertManyCount,
            deletedCount,
            deletedManyCount,
            replacementPersisted
        };
    }

    private static Book CreateBook(int id, string suffix) =>
        new()
        {
            Id = id,
            Title = $"{TestPrefix}{suffix}",
            Genre = "Testing",
            Year = 2026,
            Price = 20.00m,
            Pages = 100,
            AuthorId = 1
        };

    private static string FailProjection(Book _) =>
        throw new InvalidOperationException("Projected AnyAsync evaluated its selector.");

    private static void Ensure(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }

    private static void EnsureSequence<T>(
        IEnumerable<T> actual,
        IEnumerable<T> expected,
        string message)
    {
        var actualValues = actual.ToArray();
        var expectedValues = expected.ToArray();
        Ensure(
            actualValues.SequenceEqual(expectedValues),
            $"{message} Expected: [{string.Join(", ", expectedValues)}]; " +
            $"actual: [{string.Join(", ", actualValues)}].");
    }

    private static async Task EnsureThrowsAsync(
        Func<Task> action,
        string message,
        bool requireSingleError = true)
    {
        try
        {
            await action();
        }
        catch (OperationCanceledException) when (!requireSingleError)
        {
            return;
        }
        catch (InvalidOperationException) when (!requireSingleError)
        {
            return;
        }
        catch (InvalidOperationException exception)
            when (exception.Message.Contains(
                "more than one element",
                StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        throw new InvalidOperationException(message);
    }

    private sealed class AlternativeBookQuery : IQuery<Book>
    {
        public System.Linq.Expressions.Expression<Func<Book, bool>>? Predicate => book => book.Id == 947;
        public int? Limit => null;
        public int? Offset => null;
        public IReadOnlyList<IQueryOrder<Book>> Orderings => [];

        public IQueryable<Book> ApplyQuery(IQueryable<Book> source) =>
            source.Where(book => book.Id == 948);
    }

    private sealed class ApplyFilteredBookQuery(int selectedId) : IQuery<Book>
    {
        public System.Linq.Expressions.Expression<Func<Book, bool>>? Predicate => null;
        public int? Limit => null;
        public int? Offset => null;
        public IReadOnlyList<IQueryOrder<Book>> Orderings => [];

        public IQueryable<Book> ApplyQuery(IQueryable<Book> source) =>
            source.Where(book => book.Id == selectedId);
    }

    private sealed class ApplyFilteredProjectedBookQuery(
        int selectedId) : IQuery<Book, int>
    {
        public System.Linq.Expressions.Expression<Func<Book, int>> Selector =>
            book => book.Id;
        public System.Linq.Expressions.Expression<Func<Book, bool>>? Predicate => null;
        public int? Limit => null;
        public int? Offset => null;
        public IReadOnlyList<IQueryOrder<Book>> Orderings => [];

        public IQueryable<int> ApplyQuery(IQueryable<Book> source) =>
            source.Where(book => book.Id == selectedId).Select(Selector);
    }

    private sealed class PagedCustomBookQuery(int minimumId) : IQuery<Book>
    {
        public System.Linq.Expressions.Expression<Func<Book, bool>>? Predicate =>
            book => book.Id >= minimumId;
        public int? Limit => 1;
        public int? Offset => 1;
        public IReadOnlyList<IQueryOrder<Book>> Orderings =>
            [new QueryOrder<Book, int>(book => book.Id)];

        public IQueryable<Book> ApplyQuery(IQueryable<Book> source) =>
            new Query<Book>(Predicate, Orderings)
                .ApplyQuery(source)
                .Take(2)
                .Skip(Offset!.Value)
                .Take(Limit!.Value);
    }

    private sealed class PagedCustomProjectedBookQuery(
        int minimumId) : IQuery<Book, int>
    {
        public System.Linq.Expressions.Expression<Func<Book, int>> Selector =>
            book => book.Id;
        public System.Linq.Expressions.Expression<Func<Book, bool>>? Predicate =>
            book => book.Id >= minimumId;
        public int? Limit => 1;
        public int? Offset => 1;
        public IReadOnlyList<IQueryOrder<Book>> Orderings =>
            [new QueryOrder<Book, int>(book => book.Id)];

        public IQueryable<int> ApplyQuery(IQueryable<Book> source) =>
            new Query<Book, int>(Predicate, Selector, Orderings)
                .ApplyQuery(source)
                .Take(2)
                .Skip(Offset!.Value)
                .Take(Limit!.Value);
    }
}
