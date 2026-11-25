using RepoStack;
using TestAll.Web.Models;

namespace TestAll.Tests;

public abstract partial class AbstractionContractTests
{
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
