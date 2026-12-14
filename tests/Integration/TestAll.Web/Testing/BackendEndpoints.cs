using RepoStack;
using Npgsql;
using RepoStack.EntityFrameworkCore;
using RepoStack.PostgreSQL;
using RepoStack.SqlServer;
using TestAll.Web.Data;
using TestAll.Web.Models;

namespace TestAll.Web.Testing;

public static class BackendEndpoints
{
    private static readonly SemaphoreSlim RequestGate = new(1, 1);

    public static void MapBackend(
        WebApplication app,
        string route,
        string tag,
        string backend)
    {
        var group = app.MapGroup($"/api/{route}").WithTags(tag);
        group.AddEndpointFilter(async (context, next) =>
        {
            await RequestGate.WaitAsync(context.HttpContext.RequestAborted);
            try
            {
                return await next(context);
            }
            finally
            {
                RequestGate.Release();
            }
        });

        group.MapGet("/books", async (
            BackendResolver resolver,
            CancellationToken cancellationToken) =>
            await resolver.Resolve(backend).Provider.ToArrayAsync(cancellationToken));

        group.MapGet("/books/{id:int}", async (
            int id,
            BackendResolver resolver,
            CancellationToken cancellationToken) =>
        {
            var book = await resolver.Resolve(backend).Provider.FirstOrDefaultAsync(
                entity => entity.Id == id,
                cancellationToken);
            return book is null ? Results.NotFound() : Results.Ok(book);
        });

        group.MapPost("/books", async (
            Book book,
            BackendResolver resolver,
            CancellationToken cancellationToken) =>
        {
            await resolver.Resolve(backend).Repository.AddAsync(book, cancellationToken);
            return Results.Created($"/api/{route}/books/{book.Id}", book);
        });

        group.MapPut("/books/{id:int}", async (
            int id,
            Book input,
            BackendResolver resolver,
            CancellationToken cancellationToken) =>
        {
            var repository = resolver.Resolve(backend).Repository;
            var book = await repository.FirstOrDefaultAsync(entity => entity.Id == id, cancellationToken);
            if (book is null)
            {
                return Results.NotFound();
            }

            book.Title = input.Title;
            book.Genre = input.Genre;
            book.Subtitle = input.Subtitle;
            book.Year = input.Year;
            book.Price = input.Price;
            book.Pages = input.Pages;
            book.AuthorId = input.AuthorId;
            await repository.UpdateAsync(book, cancellationToken);
            return Results.Ok(book);
        });

        group.MapDelete("/books/{id:int}", async (
            int id,
            BackendResolver resolver,
            CancellationToken cancellationToken) =>
        {
            var context = resolver.Resolve(backend);
            await context.Transactions.BeginTransactionIfNotExistsAsync(cancellationToken);
            try
            {
                var affected = await context.Repository.DeleteManyAsync(
                    new Query<Book>(book => book.Id == id),
                    cancellationToken);
                await context.Transactions.CommitTransactionIfExistsAsync(cancellationToken);
                return affected == 0 ? Results.NotFound() : Results.NoContent();
            }
            finally
            {
                await context.Transactions.RollbackTransactionIfExistsAsync();
            }
        });

        group.MapPost("/tests/repostack", async (
            RepositoryContractExercise exercise,
            BackendResolver resolver,
            CancellationToken cancellationToken) =>
        {
            var context = resolver.Resolve(backend);
            return Results.Ok(await exercise.RunAsync(
                context.Provider,
                context.Repository,
                context.Transactions,
                cancellationToken));
        });

        group.MapPost("/tests/cancelled-add-isolation", async (
            RepositoryContractExercise exercise,
            BackendResolver resolver,
            CancellationToken cancellationToken) =>
        {
            var context = resolver.Resolve(backend);
            return Results.Ok(await exercise.RunCancelledAddIsolationAsync(
                context.Provider,
                context.Repository,
                context.Transactions,
                cancellationToken));
        });

        if (backend == BackendKeys.EntityFrameworkCore)
        {
            group.MapPost("/tests/ef-delete-database-matches", async (
                RepositoryContractExercise exercise,
                BackendResolver resolver,
                CancellationToken cancellationToken) =>
            {
                var context = resolver.Resolve(backend);
                return TypedResults.Ok(await exercise.RunEfCoreDeleteDatabaseMatchesAsync(
                    context.Repository,
                    context.Transactions,
                    cancellationToken));
            }).WithSummary("Delete a tracked book using a database-only predicate.");

            group.MapPost("/tests/ef-regressions", async (
                RepositoryContractExercise exercise,
                BackendResolver resolver,
                CancellationToken cancellationToken) =>
            {
                var context = resolver.Resolve(backend);
                return Results.Ok(await exercise.RunEfCoreRegressionsAsync(
                    context.Provider,
                    context.Repository,
                    cancellationToken));
            });

            group.MapGet("/tests/ef-di", (
                IProvider<Book> provider,
                IRepository<Book> repository,
                ITransactionManager transactions) =>
                Results.Ok(new
                {
                    Status = provider is not null &&
                             repository is not null &&
                             transactions is EntityFrameworkCoreTransactionManager
                        ? "EF Core DI passed."
                        : "EF Core DI failed."
                }));
        }

        group.MapPost("/tests/custom-query", async (
            RepositoryContractExercise exercise,
            BackendResolver resolver,
            CancellationToken cancellationToken) =>
        {
            var context = resolver.Resolve(backend);
            return Results.Ok(await exercise.RunCustomQueryRegressionAsync(
                context.Provider,
                context.Repository,
                context.Transactions,
                cancellationToken));
        });

        group.MapPost("/tests/custom-query-cleanup-failure", async (
            RepositoryContractExercise exercise,
            BackendResolver resolver,
            CancellationToken cancellationToken) =>
        {
            var context = resolver.Resolve(backend);
            return Results.Ok(await exercise.RunCustomQueryRegressionAsync(
                context.Provider,
                context.Repository,
                context.Transactions,
                cancellationToken,
                failAfterSeed: true));
        });

        group.MapPost("/tests/custom-query-cleanup-cancellation", async (
            RepositoryContractExercise exercise,
            BackendResolver resolver,
            CancellationToken cancellationToken) =>
        {
            using var operationCancellation =
                CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            var context = resolver.Resolve(backend);
            return Results.Ok(await exercise.RunCustomQueryRegressionAsync(
                context.Provider,
                context.Repository,
                context.Transactions,
                operationCancellation.Token,
                cancelAfterSeed: operationCancellation.Cancel));
        });

        group.MapPost("/tests/custom-query-pagination", async (
            RepositoryContractExercise exercise,
            BackendResolver resolver,
            CancellationToken cancellationToken) =>
        {
            var context = resolver.Resolve(backend);
            return Results.Ok(await exercise.RunCustomQueryPaginationRegressionAsync(
                context.Provider,
                context.Repository,
                context.Transactions,
                cancellationToken));
        });

        group.MapPost("/tests/custom-query-pagination-cleanup-cancellation", async (
            RepositoryContractExercise exercise,
            BackendResolver resolver,
            CancellationToken cancellationToken) =>
        {
            using var operationCancellation =
                CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            var context = resolver.Resolve(backend);
            return Results.Ok(
                await exercise.RunCustomQueryPaginationRegressionAsync(
                    context.Provider,
                    context.Repository,
                    context.Transactions,
                    operationCancellation.Token,
                    operationCancellation.Cancel));
        });

        if (backend == BackendKeys.MongoDB)
        {
            group.MapPost("/tests/mongodb-custom-delete", async (
                RepositoryContractExercise exercise,
                BackendResolver resolver,
                CancellationToken cancellationToken) =>
            {
                var context = resolver.Resolve(backend);
                return TypedResults.Ok(await exercise.RunMongoDbCustomDeleteAsync(
                    context.Repository, context.Transactions, cancellationToken));
            });
        }

        if (backend == BackendKeys.PostgreSQL)
        {
            group.MapPost("/tests/sql-explicit-key", async (
                RepositoryContractExercise exercise,
                IServiceProvider services,
                CancellationToken cancellationToken) =>
                TypedResults.Ok(await exercise.RunPostgreSqlExplicitKeyAsync(
                    services.GetRequiredKeyedService<PostgreSqlSession>(BackendKeys.PostgreSQL), cancellationToken)));

            group.MapPost("/tests/postgresql-suffix-collation", async (
                RepositoryContractExercise exercise,
                BackendResolver resolver,
                CancellationToken cancellationToken) =>
            {
                var context = resolver.Resolve(backend);
                return TypedResults.Ok(await exercise.RunPostgreSqlSuffixCollationAsync(
                    context.Provider, context.Repository, context.Transactions, cancellationToken));
            });

            group.MapPost("/tests/postgresql-identity", async (
                bool? quoted,
                RepositoryContractExercise exercise,
                IServiceProvider services,
                CancellationToken cancellationToken) =>
                Results.Ok(await exercise.RunPostgreSqlIdentityRegressionsAsync(
                    services.GetRequiredKeyedService<NpgsqlDataSource>("postgresql-data-source"),
                    quoted == true,
                    cancellationToken)));

            group.MapPost("/tests/postgresql-quoted-distinct", async (
                RepositoryContractExercise exercise,
                IServiceProvider services,
                CancellationToken cancellationToken) =>
                TypedResults.Ok(await exercise.RunPostgreSqlQuotedDistinctRegressionAsync(
                    services.GetRequiredKeyedService<PostgreSqlSession>(BackendKeys.PostgreSQL),
                    cancellationToken)))
                .WithSummary("Select distinct ordered entities with a mapped ranking column name.");
        }

        group.MapGet("/tests/nullable-sql-expression", async (
            LinqExercise exercise,
            BackendResolver resolver,
            CancellationToken cancellationToken) =>
            Results.Ok(await exercise.RunNullableSqlExpressionRegressionAsync(
                resolver.Resolve(backend).Provider,
                backend == BackendKeys.PostgreSQL,
                cancellationToken)));

        if (backend == BackendKeys.SqlServer)
        {
            group.MapPost("/tests/sql-explicit-key", async (
                RepositoryContractExercise exercise,
                IServiceProvider services,
                CancellationToken cancellationToken) =>
                TypedResults.Ok(await exercise.RunSqlServerExplicitKeyAsync(
                    services.GetRequiredKeyedService<SqlServerSession>(BackendKeys.SqlServer), cancellationToken)));

            group.MapGet("/tests/sqlserver-nullable-boolean-value", async (
                LinqExercise exercise,
                BackendResolver resolver,
                CancellationToken cancellationToken) =>
                TypedResults.Ok(await exercise.RunSqlServerNullableBooleanValueAsync(
                    resolver.Resolve(backend).Provider, cancellationToken)));

            group.MapGet("/tests/sqlserver-computed-boolean-null", async (
                LinqExercise exercise,
                BackendResolver resolver,
                CancellationToken cancellationToken) =>
                TypedResults.Ok(await exercise.RunSqlServerComputedBooleanNullCheckAsync(
                    resolver.Resolve(backend).Provider, cancellationToken)));

            group.MapGet("/tests/sqlserver-prefix", async (
                LinqExercise exercise,
                BackendResolver resolver,
                CancellationToken cancellationToken) =>
                TypedResults.Ok(await exercise.RunSqlServerPrefixAsync(
                    resolver.Resolve(backend).Provider, cancellationToken)));

            group.MapGet("/tests/sqlserver-suffix", async (
                LinqExercise exercise,
                BackendResolver resolver,
                CancellationToken cancellationToken) =>
                TypedResults.Ok(await exercise.RunSqlServerSuffixAsync(
                    resolver.Resolve(backend).Provider, cancellationToken)));

            group.MapGet("/tests/sqlserver-empty-substring", async (
                LinqExercise exercise,
                BackendResolver resolver,
                CancellationToken cancellationToken) =>
                TypedResults.Ok(await exercise.RunSqlServerEmptySubstringAsync(
                    resolver.Resolve(backend).Provider, cancellationToken)));

            group.MapPost("/tests/sqlserver-suffix-collation", async (
                RepositoryContractExercise exercise,
                BackendResolver resolver,
                CancellationToken cancellationToken) =>
            {
                var context = resolver.Resolve(backend);
                return TypedResults.Ok(await exercise.RunSqlServerSuffixCollationAsync(
                    context.Provider, context.Repository, context.Transactions, cancellationToken));
            });

            group.MapGet("/tests/sqlserver-captured-string-predicate", async (
                LinqExercise exercise,
                BackendResolver resolver,
                CancellationToken cancellationToken) =>
                TypedResults.Ok(await exercise.RunSqlServerCapturedStringPredicateAsync(
                    resolver.Resolve(backend).Provider, cancellationToken)));

            group.MapPost("/tests/sqlserver-ordered-delete", async (
                RepositoryContractExercise exercise,
                BackendResolver resolver,
                CancellationToken cancellationToken) =>
            {
                var context = resolver.Resolve(backend);
                return TypedResults.Ok(await exercise.RunSqlServerOrderedDeleteAsync(
                    context.Repository, context.Transactions, cancellationToken));
            });

            group.MapGet("/tests/sqlserver-single-projection", async (
                LinqExercise exercise,
                BackendResolver resolver,
                CancellationToken cancellationToken) =>
                TypedResults.Ok(await exercise.RunSingleProjectionAsync(
                    resolver.Resolve(backend).Provider,
                    cancellationToken)))
                .WithSummary("Select one row with a computed field and a repeated source column.");

            group.MapGet("/tests/large-sql-contains", async (
                LinqExercise exercise,
                BackendResolver resolver,
                CancellationToken cancellationToken) =>
                Results.Ok(await exercise.RunLargeSqlContainsRegressionAsync(
                    resolver.Resolve(backend).Provider,
                    cancellationToken)));

            group.MapPost("/tests/sqlserver-quoted-distinct", async (
                bool? unordered,
                RepositoryContractExercise exercise,
                IServiceProvider services,
                CancellationToken cancellationToken) =>
                Results.Ok(await exercise.RunSqlServerQuotedDistinctRegressionAsync(
                    services.GetRequiredKeyedService<SqlServerSession>(BackendKeys.SqlServer),
                    cancellationToken,
                    unordered: unordered == true)));

            group.MapPost("/tests/sqlserver-quoted-distinct-cleanup-failure", async (
                RepositoryContractExercise exercise,
                IServiceProvider services,
                CancellationToken cancellationToken) =>
                Results.Ok(await exercise.RunSqlServerQuotedDistinctRegressionAsync(
                    services.GetRequiredKeyedService<SqlServerSession>(BackendKeys.SqlServer),
                    cancellationToken,
                    failAfterInsert: true)));

            group.MapPost(
                "/tests/sqlserver-quoted-distinct-cleanup-cancellation",
                async (
                    RepositoryContractExercise exercise,
                    IServiceProvider services,
                    CancellationToken cancellationToken) =>
                {
                    using var operationCancellation =
                        CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                    return Results.Ok(
                        await exercise.RunSqlServerQuotedDistinctRegressionAsync(
                            services.GetRequiredKeyedService<SqlServerSession>(
                                BackendKeys.SqlServer),
                            operationCancellation.Token,
                            cancelAfterInsert: operationCancellation.Cancel));
                });
        }

        group.MapPost("/tests/whitespace", async (
            RepositoryContractExercise exercise,
            BackendResolver resolver,
            CancellationToken cancellationToken) =>
        {
            var context = resolver.Resolve(backend);
            return Results.Ok(await exercise.RunWhitespaceSemanticsRegressionAsync(
                context.Provider,
                context.Repository,
                context.Transactions,
                cancellationToken));
        });

        if (backend == BackendKeys.EntityFrameworkCore)
        {
            group.MapPost("/tests/ef-rollback", async (
                RepositoryContractExercise exercise,
                BackendResolver resolver,
                CancellationToken cancellationToken) =>
            {
                var context = resolver.Resolve(backend);
                return Results.Ok(await exercise.RunEfCoreRollbackRegressionAsync(
                    context.Repository,
                    context.Transactions,
                    cancellationToken));
            });
        }

        group.MapPost("/tests/whitespace-cleanup-cancellation", async (
            RepositoryContractExercise exercise,
            BackendResolver resolver,
            CancellationToken cancellationToken) =>
        {
            using var operationCancellation =
                CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            var context = resolver.Resolve(backend);
            return Results.Ok(await exercise.RunWhitespaceSemanticsRegressionAsync(
                context.Provider,
                context.Repository,
                context.Transactions,
                operationCancellation.Token,
                operationCancellation.Cancel));
        });

        group.MapGet("/tests/not-passed", () =>
            Results.Ok(new { Status = "This test did not passed." }));

        group.MapGet("/tests/linq", async (
            LinqExercise exercise,
            BackendResolver resolver,
            CancellationToken cancellationToken) =>
            Results.Ok(await exercise.RunAsync(
                resolver.Resolve(backend).Provider,
                cancellationToken)));

        if (backend == BackendKeys.PostgreSQL)
        {
            group.MapGet("/tests/postgresql-string-concatenation", async (
                LinqExercise exercise,
                BackendResolver resolver,
                CancellationToken cancellationToken) =>
                TypedResults.Ok(await exercise.RunPostgreSqlStringConcatenationAsync(
                    resolver.Resolve(backend).Provider, cancellationToken)))
                .WithSummary("Project concatenated text with null operands treated as empty strings.");
        }

        if (backend == BackendKeys.SqlServer)
        {
            group.MapGet("/tests/sqlserver-boolean-contains", async (
                LinqExercise exercise,
                BackendResolver resolver,
                CancellationToken cancellationToken) =>
                TypedResults.Ok(await exercise.RunSqlServerBooleanContainsAsync(
                    resolver.Resolve(backend).Provider, cancellationToken)))
                .WithSummary("Filter books using collection membership of computed boolean expressions.");
        }

        if (backend is BackendKeys.PostgreSQL or BackendKeys.SqlServer)
        {
            group.MapGet("/tests/sql-empty-projection", async (
                LinqExercise exercise,
                BackendResolver resolver,
                CancellationToken cancellationToken) =>
                TypedResults.Ok(await exercise.RunSqlEmptyProjectionAsync(
                    resolver.Resolve(backend).Provider, cancellationToken)));

            group.MapGet("/tests/sql-distinct-widened-projection", async (
                LinqExercise exercise,
                BackendResolver resolver,
                CancellationToken cancellationToken) =>
                TypedResults.Ok(await exercise.RunSqlDistinctWidenedProjectionAsync(
                    resolver.Resolve(backend).Provider, cancellationToken)));

            group.MapGet("/tests/sql-double-to-int", async (
                LinqExercise exercise,
                BackendResolver resolver,
                CancellationToken cancellationToken) =>
                TypedResults.Ok(await exercise.RunSqlDoubleToIntAsync(
                    resolver.Resolve(backend).Provider, cancellationToken)));

            group.MapGet("/tests/sql-decimal-to-int", async (
                bool projection,
                LinqExercise exercise,
                BackendResolver resolver,
                CancellationToken cancellationToken) =>
                TypedResults.Ok(await exercise.RunSqlDecimalToIntAsync(
                    resolver.Resolve(backend).Provider, projection, cancellationToken)));

            group.MapGet("/tests/sql-negated-lifted-comparison", async (
                LinqExercise exercise,
                BackendResolver resolver,
                CancellationToken cancellationToken) =>
                TypedResults.Ok(await exercise.RunNegatedLiftedComparisonAsync(
                    resolver.Resolve(backend).Provider, cancellationToken)));

            group.MapGet("/tests/constructed-contains", async (
                LinqExercise exercise,
                BackendResolver resolver,
                CancellationToken cancellationToken) =>
                TypedResults.Ok(await exercise.RunConstructedContainsRegressionAsync(
                    resolver.Resolve(backend).Provider,
                    cancellationToken)))
                .WithSummary("Count matches for empty and populated constructed collections.");

            group.MapGet("/tests/widened-arithmetic", async (
                LinqExercise exercise,
                BackendResolver resolver,
                CancellationToken cancellationToken) =>
                TypedResults.Ok(await exercise.RunWidenedArithmeticAsync(
                    resolver.Resolve(backend).Provider,
                    cancellationToken)))
                .WithSummary("Evaluate SQL arithmetic after widening an integer column.");

            group.MapGet("/tests/sql-bitwise-projection", async (
                LinqExercise exercise,
                BackendResolver resolver,
                CancellationToken cancellationToken) =>
                TypedResults.Ok(await exercise.RunSqlBitwiseProjectionAsync(
                    resolver.Resolve(backend).Provider, cancellationToken)));
        }

        group.MapGet("/tests/null-semantics", async (
            LinqExercise exercise,
            BackendResolver resolver,
            CancellationToken cancellationToken) =>
            Results.Ok(await exercise.RunNullSemanticsAsync(
                resolver.Resolve(backend).Provider,
                cancellationToken)));

        group.MapGet("/tests/distinct-ordering", async (
            LinqExercise exercise,
            BackendResolver resolver,
            CancellationToken cancellationToken) =>
            Results.Ok(await exercise.RunDistinctOrderingAsync(
                resolver.Resolve(backend).Provider,
                cancellationToken)));

        group.MapGet("/tests/distinct-pagination", async (
            LinqExercise exercise,
            BackendResolver resolver,
            CancellationToken cancellationToken) =>
            Results.Ok(await exercise.RunDistinctPaginationAsync(
                resolver.Resolve(backend).Provider,
                cancellationToken)));

        group.MapPost("/tests/all", async (
            RepositoryContractExercise repositoryExercise,
            LinqExercise linqExercise,
            BackendResolver resolver,
            CancellationToken cancellationToken) =>
        {
            var context = resolver.Resolve(backend);
            var repository = await repositoryExercise.RunAsync(
                context.Provider,
                context.Repository,
                context.Transactions,
                cancellationToken);
            var linq = await linqExercise.RunAsync(context.Provider, cancellationToken);
            return Results.Ok(new { Repository = repository, Linq = linq, Status = "All tests passed." });
        });
    }
}
