namespace RepoStack.Tests;

public sealed partial class RelationalProviderTests : IAsyncLifetime
{
    private sealed class Row
    {
        public long Id { get; set; }
        public string Label { get; set; } = "";
    }

    private sealed class CustomQuery : Query<Row>, IQuery<Row>
    {
        IQueryable<Row> IQuery<Row>.ApplyQuery(IQueryable<Row> source) => source.Where(r => r.Id > 1);
    }

    private sealed class CustomProjection() : Query<Row, string>(null, r => r.Label), IQuery<Row, string>
    {
        IQueryable<string> IQuery<Row, string>.ApplyQuery(IQueryable<Row> source) => source.Select(r => r.Label);
    }

    private readonly IRepository<Row> repository;
    private readonly ITransactionManager transactions;
    private readonly CancellationToken cancelled = new(canceled: true);

    public Task InitializeAsync() => Task.CompletedTask;

    private async Task AssertCancelled(Func<Task> operation)
    {
        var error = await Assert.ThrowsAnyAsync<OperationCanceledException>(operation);
        Assert.Equal(cancelled, error.CancellationToken);
    }

    [Fact]
    public async Task CancelledSessionOperationsLeaveTheSessionIdle()
    {
        await AssertCancelled(() => session.GetConnectionAsync(cancelled).AsTask());
        await AssertCancelled(() => transactions.BeginTransactionIfNotExistsAsync(cancelled).AsTask());
        await transactions.CommitTransactionIfExistsAsync(default);
        await transactions.RollbackTransactionIfExistsAsync();
        Assert.False(transactions.IsTransactionStarted);
    }

    [Fact]
    public async Task EntityReadsForwardCancellation()
    {
        IQueryOrder<Row>[] orders = [new QueryOrder<Row, string>(r => r.Label)];
        await AssertCancelled(() => repository.ToArrayAsync(cancelled).AsTask());
        await AssertCancelled(() => repository.ToArrayAsync(r => r.Id > 0, orders, 2, 1, cancelled).AsTask());
        await AssertCancelled(() => repository.DistinctAsync(new Query<Row>(orderings: orders, limit: 2), cancelled).AsTask());
        await AssertCancelled(() => repository.FirstAsync(cancelled).AsTask());
        await AssertCancelled(() => repository.FirstOrDefaultAsync(cancelled).AsTask());
        await AssertCancelled(() => repository.FirstAsync(r => r.Id > 0, cancelled).AsTask());
        await AssertCancelled(() => repository.FirstOrDefaultAsync(r => r.Id > 0, cancelled).AsTask());
        await AssertCancelled(() => repository.FirstAsync(null, orders, 1, 1, cancelled).AsTask());
        await AssertCancelled(() => repository.FirstOrDefaultAsync(null, orders, 1, 1, cancelled).AsTask());
        await AssertCancelled(() => repository.SingleAsync(cancelled).AsTask());
        await AssertCancelled(() => repository.SingleOrDefaultAsync(cancelled).AsTask());
        await AssertCancelled(() => repository.SingleAsync(r => r.Id == 1, cancelled).AsTask());
        await AssertCancelled(() => repository.SingleOrDefaultAsync(r => r.Id == 1, cancelled).AsTask());
        await AssertCancelled(() => repository.SingleOrDefaultAsync(null, orders, 1, 1, cancelled).AsTask());
    }

    [Fact]
    public async Task ProjectedReadsForwardCancellation()
    {
        var query = new Query<Row, string>(r => r.Id > 0, r => r.Label,
            [new QueryOrder<Row, long>(r => r.Id)], limit: 2, offset: 1);
        await AssertCancelled(() => repository.ToArrayAsync(query, cancelled).AsTask());
        await AssertCancelled(() => repository.DistinctAsync(query, cancelled).AsTask());
        await AssertCancelled(() => repository.FirstAsync(query, cancelled).AsTask());
        await AssertCancelled(() => repository.FirstOrDefaultAsync(query, cancelled).AsTask());
        await AssertCancelled(() => repository.SingleAsync(query, cancelled).AsTask());
        await AssertCancelled(() => repository.SingleOrDefaultAsync(query, cancelled).AsTask());
        await AssertCancelled(() => repository.CountAsync(query, cancelled).AsTask());
        await AssertCancelled(() => repository.AnyAsync(query, cancelled).AsTask());
    }

    [Fact]
    public async Task AggregatesForwardCancellation()
    {
        await AssertCancelled(() => repository.AnyAsync(cancelled).AsTask());
        await AssertCancelled(() => repository.AnyAsync(r => r.Id > 0, cancelled).AsTask());
        await AssertCancelled(() => repository.CountAsync(cancelled).AsTask());
        await AssertCancelled(() => repository.CountAsync(r => r.Id > 0, cancelled).AsTask());
        await AssertCancelled(() => repository.MinAsync(r => r.Label, cancelled).AsTask());
        await AssertCancelled(() => repository.MaxAsync(r => r.Label, cancelled).AsTask());
        await AssertCancelled(() => repository.MinAsync(r => r.Id, cancelled).AsTask());
        await AssertCancelled(() => repository.MaxAsync(r => r.Id, cancelled).AsTask());
    }

    [Fact]
    public async Task CustomQueriesCannotTriggerImplicitFullTableReads()
    {
        var query = new CustomQuery();
        var projection = new CustomProjection();
        await Assert.ThrowsAsync<NotSupportedException>(() => repository.ToArrayAsync(query, default).AsTask());
        await Assert.ThrowsAsync<NotSupportedException>(() => repository.CountAsync(query, default).AsTask());
        await Assert.ThrowsAsync<NotSupportedException>(() => repository.AnyAsync(query, default).AsTask());
        await Assert.ThrowsAsync<NotSupportedException>(() => repository.DistinctAsync(projection, default).AsTask());
        await Assert.ThrowsAsync<NotSupportedException>(() => repository.CountAsync(projection, default).AsTask());
        await Assert.ThrowsAsync<NotSupportedException>(() => repository.AnyAsync(projection, default).AsTask());
        await Assert.ThrowsAsync<NotSupportedException>(() => repository.MinAsync(r => r.Id, query, default).AsTask());
        await Assert.ThrowsAsync<NotSupportedException>(() => repository.MaxAsync(r => r.Label, query, default).AsTask());
    }

    [Fact]
    public async Task InvalidBatchesFailBeforeOpeningATransaction()
    {
        Row[] duplicates = [new() { Id = 1 }, new() { Id = 1 }];
        await Assert.ThrowsAsync<ArgumentException>(() => repository.UpdateManyAsync(duplicates, default).AsTask());
        await Assert.ThrowsAsync<ArgumentException>(() => repository.UpsertManyAsync(duplicates, default).AsTask());
        await Assert.ThrowsAsync<ArgumentException>(() => repository.AddManyAsync([null!], default).AsTask());
        Assert.False(transactions.IsTransactionStarted);
    }

    [Fact]
    public async Task CancelledWritesDoNotStartATransaction()
    {
        var row = new Row { Id = 1 };
        await AssertCancelled(() => repository.AddAsync(row, cancelled).AsTask());
        await AssertCancelled(() => repository.AddManyAsync([row], cancelled).AsTask());
        await AssertCancelled(() => repository.UpdateAsync(row, cancelled).AsTask());
        await AssertCancelled(() => repository.UpdateManyAsync([row], cancelled).AsTask());
        await AssertCancelled(() => repository.UpsertAsync(row, cancelled).AsTask());
        await AssertCancelled(() => repository.UpsertManyAsync([row], cancelled).AsTask());
        await AssertCancelled(() => repository.DeleteAsync(r => r.Id == 1, cancelled).AsTask());
        await AssertCancelled(() => repository.DeleteManyAsync(r => r.Id > 0, cancelled).AsTask());
        Assert.False(transactions.IsTransactionStarted);
    }

    private sealed class RecordingTransactions : ITransactionManager
    {
        public bool IsTransactionStarted { get; private set; }
        public int Rollbacks { get; private set; }

        public ValueTask BeginTransactionIfNotExistsAsync(CancellationToken cancellationToken)
        {
            IsTransactionStarted = true;
            return ValueTask.CompletedTask;
        }

        public ValueTask CommitTransactionIfExistsAsync(CancellationToken cancellationToken) =>
            throw new InvalidOperationException("A failed write cannot commit.");

        public ValueTask RollbackTransactionIfExistsAsync()
        {
            IsTransactionStarted = false;
            Rollbacks++;
            return ValueTask.CompletedTask;
        }
    }

    [Fact]
    public async Task ConnectionFailureReleasesSessionAndRollsBackEveryOwnedTransaction()
    {
        var manager = new RecordingTransactions();
        var unavailable = CreateUnavailableRepository(manager);
        var row = new Row { Id = 1 };
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var token = timeout.Token;
        Func<Task>[] writes =
        [
            () => unavailable.AddManyAsync([row], token).AsTask(),
            () => unavailable.UpdateAsync(row, token).AsTask(),
            () => unavailable.UpsertManyAsync([row], token).AsTask(),
            () => unavailable.DeleteAsync(r => r.Id == 1, token).AsTask(),
            () => unavailable.DeleteManyAsync(r => r.Id > 0, token).AsTask()
        ];

        foreach (var write in writes)
        {
            await Assert.ThrowsAsync(ConnectionError, write);
            Assert.False(manager.IsTransactionStarted);
        }
        Assert.Equal(writes.Length, manager.Rollbacks);
        await Assert.ThrowsAsync(ConnectionError, () => unavailable.AddAsync(row, token).AsTask());
        await Assert.ThrowsAsync(ConnectionError, () => unavailable.UpsertAsync(row, token).AsTask());
        Assert.Equal(writes.Length, manager.Rollbacks);
        await Assert.ThrowsAsync(ConnectionError, () => transactions.BeginTransactionIfNotExistsAsync(token).AsTask());
        Assert.False(transactions.IsTransactionStarted);
    }

    [Fact]
    public void MembershipOnEitherSideOfEqualityBecomesParameterizedIn()
    {
        long[] ids = [12, 31];
        var left = builder.Build(new Query<Row>(r => ids.Any(id => id == r.Id)));
        var right = builder.Build(new Query<Row>(r => ids.Any(id => r.Id == id)));
        Assert.Contains(" IN (", left.Sql);
        Assert.Equal(left.Sql, right.Sql);
        AssertMembershipParameters(ids, left);
        Assert.Equal(left.Parameters, right.Parameters);
        Assert.Throws<NotSupportedException>(() =>
            builder.Build(new Query<Row>(r => ids.Any(id => id == r.Id + id))));
    }

    [Fact]
    public void StringTransformsAreTranslatedAndKeepLiteralTextInParameters()
    {
        const string text = "O'Brien%";
        var command = builder.Build(new Query<Row>(r => r.Label.Trim().ToLower().Contains(text) || r.Label.Equals(text)));
        Assert.Contains("LOWER(", command.Sql);
        Assert.Contains("TRIM(", command.Sql);
        Assert.DoesNotContain(text, command.Sql);
        Assert.Contains(command.Parameters, p => Equals(p.Value, text));
    }

    [Fact]
    public void UnsupportedStringOverloadsFailInsteadOfDroppingArguments()
    {
        Assert.Throws<NotSupportedException>(() =>
            builder.Build(new Query<Row>(r => r.Label.Contains("a", StringComparison.OrdinalIgnoreCase))));
        Assert.Throws<NotSupportedException>(() =>
            builder.Build(new Query<Row>(r => r.Label.Trim('x') == "label")));
        Assert.Throws<NotSupportedException>(() =>
            builder.Build(new Query<Row>(r => r.Label.Substring(1) == "label")));
    }

    [Fact]
    public void BooleanAndNumericXorUseDifferentOperators()
    {
        var command = builder.Build(new Query<Row>(r => ((-r.Id ^ 2L) <= 5) ^ (r.Id % 2 == 0)));
        Assert.Contains(" " + IntegralXor + " ", command.Sql);
        Assert.Contains(" <> ", command.Sql);
        Assert.Contains(" % ", command.Sql);
        Assert.Contains(" <= ", command.Sql);
    }
}
