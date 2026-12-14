using RepoStack;
using TestAll.Web.Models;

namespace TestAll.Tests;

public abstract partial class AbstractionContractTests
{
    private static async Task AssertDuplicateKeyAsync(Func<Task> write)
    {
        var error = await Record.ExceptionAsync(write);
        Assert.True(error?.GetBaseException() is Npgsql.PostgresException { SqlState: "23505" }
            or Microsoft.Data.Sqlite.SqliteException { SqliteExtendedErrorCode: 1555 or 2067 }
            or Microsoft.Data.SqlClient.SqlException { Number: 2601 or 2627 } ||
            error is MongoDB.Driver.MongoException && error.ToString().Contains("E11000"), error?.ToString());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task RepeatedKeysAreRejectedBeforeModifyingRows(bool upsert) =>
        WithRows([BookAt(0)], async (_, repository, transactions) =>
        {
            var duplicates = new[] { BookAt(0, pages: 12), BookAt(0, pages: 14) };
            await transactions.BeginTransactionIfNotExistsAsync(Token);
            await Assert.ThrowsAsync<ArgumentException>(() => upsert
                ? repository.UpsertManyAsync(duplicates, Token).AsTask()
                : repository.UpdateManyAsync(duplicates, Token).AsTask());
            Assert.True(transactions.IsTransactionStarted);
            await transactions.CommitTransactionIfExistsAsync(Token);
            await AssertPersisted((0, 10));
        });

    [Fact]
    public Task ConcurrentBatchesInOneScopeAreIndependent() =>
        WithRows([], async (_, repository, transactions) =>
        {
            await Task.WhenAll(repository.AddManyAsync([BookAt(0), BookAt(1)], Token).AsTask(),
                repository.AddManyAsync([BookAt(2), BookAt(3)], Token).AsTask());
            Assert.False(transactions.IsTransactionStarted);
            await AssertPersisted((0, 10), (1, 10), (2, 10), (3, 10));
        });

    [Fact]
    public Task ConcurrentDeletesHaveOneWinner() =>
        WithRows([BookAt(0)], async (_, _, _) =>
        {
            async Task<int> DeleteAsync()
            {
                await using var scope = openScope();
                return await scope.Backend.Repository.DeleteAsync(b => b.Id == Start, Token);
            }

            var attempts = new[] { DeleteAsync(), DeleteAsync() };
            var error = await Assert.ThrowsAsync<InvalidOperationException>(() => Task.WhenAll(attempts));
            Assert.NotEmpty(error.Message);
            Assert.Equal(1, await Assert.Single(attempts, t => t.IsCompletedSuccessfully));
            await AssertPersisted();
        });

    [Fact]
    public Task TruncatedPriceDoesNotDeleteFractionalMatches() =>
        WithRows([BookAt(0, pages: 7), BookAt(1, pages: 8)], async (_, repository, _) =>
        {
            Assert.Equal(1, await repository.DeleteManyAsync(
                InTestRange(x => (long)x.Price != 1L), Token));
            await AssertPersisted((0, 7));
        });

    [Fact]
    public Task StandaloneBatchesCommitAndReleaseTheirTransactions() =>
        WithRows([], async (_, repository, transactions) =>
        {
            await repository.AddManyAsync([BookAt(0), BookAt(1)], Token);
            Assert.False(transactions.IsTransactionStarted);
            await AssertPersisted((0, 10), (1, 10));

            Assert.Equal(2, await repository.UpdateManyAsync([BookAt(0, pages: 20), BookAt(1, pages: 30)], Token));
            Assert.False(transactions.IsTransactionStarted);
            await AssertPersisted((0, 20), (1, 30));

            Assert.Equal(2, await repository.UpsertManyAsync([BookAt(1, pages: 40), BookAt(2)], Token));
            Assert.False(transactions.IsTransactionStarted);
            await AssertPersisted((0, 20), (1, 40), (2, 10));

            Assert.Equal(3, await repository.DeleteManyAsync(InRange, Token));
            Assert.False(transactions.IsTransactionStarted);
            await AssertPersisted();
        });

    [Fact]
    public Task DuplicateKeyRollsBackEarlierInsertsAndAllowsAnotherBatch() =>
        WithRows([BookAt(1)], async (_, _, _) =>
        {
            // Use a fresh scope so EF Core reaches the database instead of rejecting a tracked key.
            await using var scope = openScope();
            var (_, repository, transactions) = scope.Backend;
            await AssertDuplicateKeyAsync(() =>
                repository.AddManyAsync([BookAt(0), BookAt(1, pages: 20)], Token).AsTask());
            Assert.False(transactions.IsTransactionStarted);
            await AssertPersisted((1, 10));

            await repository.AddManyAsync([BookAt(0)], Token);
            await AssertPersisted((0, 10), (1, 10));
        });

    [Fact]
    public Task StandaloneUpdateWithMissingKeyLeavesNoOpenTransaction() =>
        WithRows([BookAt(0)], async (_, repository, transactions) =>
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                repository.UpdateManyAsync([BookAt(0, pages: 20), BookAt(1)], Token).AsTask());
            Assert.False(transactions.IsTransactionStarted);
            await AssertPersisted((0, 10));
        });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task FailedInsertRollsBackTheEntireTransaction(bool batch) =>
        WithRows([BookAt(1)], async (_, _, _) =>
        {
            // Use a fresh scope so EF Core reaches the database instead of rejecting a tracked key.
            await using var scope = openScope();
            var (_, repository, transactions) = scope.Backend;
            await transactions.BeginTransactionIfNotExistsAsync(Token);
            await repository.AddAsync(BookAt(2), Token);

            await AssertDuplicateKeyAsync(() => batch
                ? repository.AddManyAsync([BookAt(0), BookAt(1, pages: 20)], Token).AsTask()
                : repository.AddAsync(BookAt(1, pages: 20), Token).AsTask());

            Assert.False(transactions.IsTransactionStarted);
            await transactions.CommitTransactionIfExistsAsync(Token);
            await transactions.RollbackTransactionIfExistsAsync();
            await AssertPersisted((1, 10));
            await repository.AddAsync(BookAt(2, pages: 30), Token);
            await AssertPersisted((1, 10), (2, 30));
        });

    [Fact]
    public Task MissingSingleUpdateIsAValidationFailure() =>
        WithRows([], async (_, repository, transactions) =>
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                repository.UpdateAsync(BookAt(0), Token).AsTask());
            Assert.False(transactions.IsTransactionStarted);

            await transactions.BeginTransactionIfNotExistsAsync(Token);
            await repository.AddAsync(BookAt(1), Token);
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                repository.UpdateAsync(BookAt(0), Token).AsTask());
            Assert.True(transactions.IsTransactionStarted);
            await transactions.CommitTransactionIfExistsAsync(Token);
            await transactions.CommitTransactionIfExistsAsync(Token);
            await AssertPersisted((1, 10));
        });

    [Fact]
    public Task UpdatesAndUpsertsCountOnlyChangedOrInsertedEntities() =>
        WithRows([BookAt(0), BookAt(1)], async (_, repository, _) =>
        {
            Assert.Equal(0, await repository.UpdateAsync(BookAt(0), Token));
            Assert.Equal(1, await repository.UpdateAsync(BookAt(0, pages: 20), Token));
            Assert.Equal(0, await repository.UpdateManyAsync([BookAt(0, pages: 20), BookAt(1)], Token));
            Assert.Equal(0, await repository.UpsertAsync(BookAt(1), Token));
            Assert.Equal(1, await repository.UpsertAsync(BookAt(2), Token));
            Assert.Equal(2, await repository.UpsertManyAsync([BookAt(1), BookAt(2, pages: 40), BookAt(3)], Token));
            Assert.Equal(0, await repository.UpsertManyAsync([BookAt(2, pages: 40), BookAt(3)], Token));
            await AssertPersisted((0, 20), (1, 10), (2, 40), (3, 10));
        });

    [Fact]
    public Task InvalidArgumentsAndPreCancelledWritesPreserveTheTransaction() =>
        WithRows([], async (_, repository, transactions) =>
        {
            await transactions.BeginTransactionIfNotExistsAsync(Token);
            await repository.AddAsync(BookAt(0), Token);
            await Assert.ThrowsAsync<ArgumentException>(() => repository.AddManyAsync([], Token).AsTask());
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                repository.UpsertAsync(BookAt(1), new CancellationToken(canceled: true)).AsTask());
            Assert.True(transactions.IsTransactionStarted);
            await transactions.RollbackTransactionIfExistsAsync();
            await transactions.RollbackTransactionIfExistsAsync();
            await AssertPersisted();
        });

    [Fact]
    public Task PredicateDeleteOnlyRemovesTheMatchingRow() =>
        WithRows([BookAt(0), BookAt(1)], async (_, repository, _) =>
        {
            Assert.Equal(1, await repository.DeleteAsync(book => book.Id == Start + 1, Token));
            await AssertPersisted((0, 10));
        });

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public Task PredicateDeleteRequiresExactlyOneMatch(int matches) =>
        WithRows([BookAt(0), BookAt(1)], async (_, repository, _) =>
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                repository.DeleteAsync(book => book.Id >= Start && book.Id < Start + matches, Token).AsTask());
            await AssertPersisted((0, 10), (1, 10));
        });

    [Fact]
    public Task NullPredicateDeleteRejectsMultipleRows() =>
        WithRows([BookAt(0), BookAt(1)], async (_, repository, _) =>
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                repository.DeleteAsync(predicate: null, cancellationToken: Token).AsTask());
            await AssertPersisted((0, 10), (1, 10));
        });

    [Fact]
    public Task CanReuseADeletedKey() =>
        WithRows([], async (_, repository, _) =>
        {
            var target = new Query<Book>(book => book.Id == Start);
            await repository.AddAsync(BookAt(0), Token);
            Assert.Equal(1, await repository.DeleteAsync(target, Token));
            await AssertPersisted();
            await repository.AddAsync(BookAt(0, pages: 40), Token);
            await AssertPersisted((0, 40));
        });

    [Fact]
    public Task MixedBulkUpsertUpdatesAndInsertsWithoutChangingOtherRows() =>
        WithRows([BookAt(0), BookAt(2)], async (_, repository, transactions) =>
        {
            await transactions.BeginTransactionIfNotExistsAsync(Token);
            Assert.Equal(2, await repository.UpsertManyAsync([BookAt(0, pages: 20), BookAt(1, pages: 30)], Token));
            await transactions.CommitTransactionIfExistsAsync(Token);
            await AssertPersisted((0, 20), (1, 30), (2, 10));
        });

    [Fact]
    public Task BulkUpdateRejectsTheWholeBatchWhenAKeyIsMissing() =>
        WithRows([BookAt(0), BookAt(2)], async (provider, repository, transactions) =>
        {
            await transactions.BeginTransactionIfNotExistsAsync(Token);
            await repository.AddAsync(BookAt(3), Token);

            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                repository.UpdateManyAsync([BookAt(0, pages: 20), BookAt(1, pages: 30)], Token).AsTask());
            Assert.True(transactions.IsTransactionStarted);
            await AssertRows(provider, (0, 10), (2, 10), (3, 10));
            await transactions.CommitTransactionIfExistsAsync(Token);
            await AssertPersisted((0, 10), (2, 10), (3, 10));
        });

    [Fact]
    public Task BulkUpdateAcceptsExistingKeysEvenWhenSomeValuesAreUnchanged() =>
        WithRows([BookAt(0), BookAt(2)], async (_, repository, transactions) =>
        {
            await transactions.BeginTransactionIfNotExistsAsync(Token);
            Assert.Equal(1, await repository.UpdateManyAsync([BookAt(0, pages: 20), BookAt(2)], Token));
            await transactions.CommitTransactionIfExistsAsync(Token);
            await AssertPersisted((0, 20), (2, 10));
        });

    [Fact]
    public Task BulkDeleteByPredicateRemovesAllMatchesAndReturnsZeroOnRepeat() =>
        WithRows([BookAt(0), BookAt(1), BookAt(2)], async (_, repository, transactions) =>
        {
            await transactions.BeginTransactionIfNotExistsAsync(Token);
            Assert.Equal(2, await repository.DeleteManyAsync(
                book => book.Id >= Start && book.Id < Start + 2, Token));
            Assert.Equal(0, await repository.DeleteManyAsync(book => book.Id == Start, Token));
            await transactions.CommitTransactionIfExistsAsync(Token);
            await AssertPersisted((2, 10));
        });

    [Fact]
    public Task BulkDeleteOnlyRemovesTheSelectedPage() =>
        WithRows([BookAt(0), BookAt(1), BookAt(2), BookAt(3)], async (_, repository, transactions) =>
        {
            await transactions.BeginTransactionIfNotExistsAsync(Token);
            var descending = new QueryOrder<Book, int>(book => book.Id, descending: true);
            Assert.Equal(2, await repository.DeleteManyAsync(
                new Query<Book>(InRange, [descending], limit: 2, offset: 1), Token));
            await transactions.CommitTransactionIfExistsAsync(Token);
            await AssertPersisted((0, 10), (3, 10));
        });

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public Task SingleDeleteRejectsNonUniqueSelectionWithoutChangingRows(int matches) =>
        WithRows([BookAt(0), BookAt(1)], async (_, repository, _) =>
        {
            var query = new Query<Book>(book => book.Id >= Start && book.Id < Start + matches,
                [ById], limit: 1);
            await Assert.ThrowsAsync<InvalidOperationException>(() => repository.DeleteAsync(query, Token).AsTask());
            await AssertPersisted((0, 10), (1, 10));
        });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task TransactionCommitsOrRollsBackMixedWritesTogether(bool commit) =>
        WithRows([BookAt(0), BookAt(1)], async (provider, repository, transactions) =>
        {
            Assert.False(transactions.IsTransactionStarted);
            await transactions.BeginTransactionIfNotExistsAsync(Token);
            await repository.AddAsync(BookAt(2, pages: 20), Token);
            await transactions.BeginTransactionIfNotExistsAsync(Token);
            Assert.Equal(1, await repository.UpdateAsync(BookAt(0, pages: 30), Token));
            Assert.Equal(1, await repository.DeleteAsync(new Query<Book>(book => book.Id == Start + 1), Token));
            await AssertRows(provider, (0, 30), (2, 20));
            if (commit)
                await transactions.CommitTransactionIfExistsAsync(Token);
            else
                await transactions.RollbackTransactionIfExistsAsync();
            Assert.False(transactions.IsTransactionStarted);
            await AssertPersisted(commit ? [(0, 30), (2, 20)] : [(0, 10), (1, 10)]);
        });

    [Fact]
    public Task CancelledBulkAddDoesNotLeakIntoTheNextWrite() =>
        WithRows([BookAt(0)], async (_, repository, transactions) =>
        {
            await transactions.BeginTransactionIfNotExistsAsync(Token);
            using var cancelled = new CancellationTokenSource();
            cancelled.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                repository.AddManyAsync([BookAt(1), BookAt(2)], cancelled.Token).AsTask());
            await repository.AddAsync(BookAt(3), Token);
            await transactions.CommitTransactionIfExistsAsync(Token);
            await AssertPersisted((0, 10), (3, 10));
        });
}
