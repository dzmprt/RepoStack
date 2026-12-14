using MongoDB.Bson;
using MongoDB.Bson.Serialization;
using MongoDB.Driver;
using Moq;

namespace RepoStack.MongoDB.Tests;

public sealed class MongoRepositoryTests : IDisposable
{
    public sealed class Row
    {
        public long Id { get; init; }
        public string Label { get; init; } = "";
        public byte[] Payload { get; init; } = [];
    }

    private readonly Mock<IMongoCollection<Row>> collection = new(MockBehavior.Strict);
    private readonly Mock<IClientSessionHandle> session = new();
    private readonly MongoDBTransactionManager transactions;
    private readonly BaseMongoDBRepository<Row> repository;
    private readonly Row[] rows = [new() { Id = 1 }, new() { Id = 2 }];

    public MongoRepositoryTests()
    {
        var client = new Mock<IMongoClient>();
        client.SetupGet(c => c.Settings).Returns(new MongoClientSettings());
        var database = new Mock<IMongoDatabase>();
        client.Setup(c => c.StartSessionAsync(null, default)).ReturnsAsync(session.Object);
        database.Setup(d => d.GetCollection<Row>("Row", null)).Returns(collection.Object);
        database.SetupGet(d => d.Client).Returns(client.Object);
        collection.SetupGet(c => c.Database).Returns(database.Object);
        collection.SetupGet(c => c.DocumentSerializer).Returns(BsonSerializer.LookupSerializer<Row>());
        collection.SetupGet(c => c.Settings).Returns(new MongoCollectionSettings());
        collection.SetupGet(c => c.CollectionNamespace).Returns(new CollectionNamespace("tests", "Row"));
        var active = false;
        session.SetupGet(s => s.IsInTransaction).Returns(() => active);
        session.Setup(s => s.StartTransaction(null)).Callback(() => active = true);
        session.Setup(s => s.CommitTransactionAsync(default)).Callback(() => active = false).Returns(Task.CompletedTask);
        session.Setup(s => s.AbortTransactionAsync(default)).Callback(() => active = false).Returns(Task.CompletedTask);
        transactions = new MongoDBTransactionManager(client.Object);
        repository = new BaseMongoDBRepository<Row>(database.Object, new MongoDBOptions(), transactions);
    }

    public void Dispose() => transactions.Dispose();

    [Fact]
    public async Task SingleInsertDoesNotRequireATransaction()
    {
        collection.Setup(c => c.InsertOneAsync(rows[0], null, default)).Returns(Task.CompletedTask);
        await repository.AddAsync(rows[0], default);
        collection.Verify(c => c.InsertOneAsync(rows[0], null, default), Times.Once);
        Assert.Null(transactions.Session);
    }

    [Fact]
    public async Task BatchInsideCallerTransactionDoesNotCommitIt()
    {
        collection.Setup(c => c.InsertManyAsync(session.Object, rows, null, default)).Returns(Task.CompletedTask);
        await transactions.BeginTransactionIfNotExistsAsync(default);
        await transactions.BeginTransactionIfNotExistsAsync(default);
        await repository.AddManyAsync(rows, default);
        Assert.True(transactions.IsTransactionStarted);
        session.Verify(s => s.StartTransaction(null), Times.Once);
        session.Verify(s => s.CommitTransactionAsync(default), Times.Never);
        await transactions.RollbackTransactionIfExistsAsync();
        await transactions.RollbackTransactionIfExistsAsync();
        session.Verify(s => s.AbortTransactionAsync(default), Times.Once);
    }

    [Theory]
    [InlineData(0, false, 0)]
    [InlineData(1, false, 1)]
    [InlineData(0, true, 1)]
    public async Task ReplacementCountsOnlyChangesAndInserts(long modified, bool insert, int expected)
    {
        collection.Setup(c => c.ReplaceOneAsync(It.IsAny<FilterDefinition<Row>>(), rows[0],
                It.Is<ReplaceOptions>(o => o.IsUpsert == insert), default))
            .ReturnsAsync(new ReplaceOneResult.Acknowledged(insert ? 0 : 1, modified, insert ? new BsonInt64(1) : null));

        var count = insert ? await repository.UpsertAsync(rows[0], default) : await repository.UpdateAsync(rows[0], default);
        Assert.Equal(expected, count);
    }

    [Fact]
    public async Task MissingSingleUpdateIsNotReportedAsUnchanged()
    {
        collection.Setup(c => c.ReplaceOneAsync(It.IsAny<FilterDefinition<Row>>(), rows[0],
            It.IsAny<ReplaceOptions>(), default)).ReturnsAsync(new ReplaceOneResult.Acknowledged(0, 0, null));
        await Assert.ThrowsAsync<InvalidOperationException>(() => repository.UpdateAsync(rows[0], default).AsTask());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DuplicateIdsAbortOwnedTransactionBeforeWriting(bool upsert)
    {
        Row[] duplicates = [rows[0], new() { Id = rows[0].Id }];
        await Assert.ThrowsAsync<ArgumentException>(() => upsert
            ? repository.UpsertManyAsync(duplicates, default).AsTask()
            : repository.UpdateManyAsync(duplicates, default).AsTask());
        session.Verify(s => s.AbortTransactionAsync(default), Times.Once);
        Assert.False(transactions.IsTransactionStarted);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task BatchReplacesEachDocumentAndCountsOnlyModifications(bool upsert)
    {
        collection.Setup(c => c.CountDocumentsAsync(session.Object, It.IsAny<FilterDefinition<Row>>(), null, default))
            .ReturnsAsync(2);
        collection.Setup(c => c.BulkWriteAsync(session.Object, It.IsAny<IEnumerable<WriteModel<Row>>>(), null, default))
            .ReturnsAsync((IClientSessionHandle _, IEnumerable<WriteModel<Row>> writes, BulkWriteOptions _, CancellationToken _) =>
            {
                var models = writes.Cast<ReplaceOneModel<Row>>().ToArray();
                Assert.Equal(rows, models.Select(m => m.Replacement));
                Assert.All(models, m => Assert.Equal(upsert, m.IsUpsert));
                return new BulkWriteResult<Row>.Acknowledged(2, 2, 0, 0, 1, models, []);
            });

        var count = upsert ? await repository.UpsertManyAsync(rows, default) : await repository.UpdateManyAsync(rows, default);
        Assert.Equal(1, count);
        session.Verify(s => s.CommitTransactionAsync(default), Times.Once);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task MissingDocumentBeforeOrDuringWriteAbortsBatch(int found)
    {
        collection.Setup(c => c.CountDocumentsAsync(session.Object, It.IsAny<FilterDefinition<Row>>(), null, default))
            .ReturnsAsync(found);
        collection.Setup(c => c.BulkWriteAsync(session.Object, It.IsAny<IEnumerable<WriteModel<Row>>>(), null, default))
            .ReturnsAsync(new BulkWriteResult<Row>.Acknowledged(2, 1, 0, 0, 1, [], []));
        await Assert.ThrowsAsync<InvalidOperationException>(() => repository.UpdateManyAsync(rows, default).AsTask());
        collection.Verify(c => c.BulkWriteAsync(session.Object, It.IsAny<IEnumerable<WriteModel<Row>>>(), null, default),
            found == 2 ? Times.Once() : Times.Never());
        session.Verify(s => s.AbortTransactionAsync(default), Times.Once);
    }

    [Fact]
    public async Task DeleteManyPreservesPredicate()
    {
        collection.Setup(c => c.DeleteManyAsync(session.Object, It.IsAny<FilterDefinition<Row>>(), null, default))
            .ReturnsAsync((IClientSessionHandle _, FilterDefinition<Row> filter, DeleteOptions _, CancellationToken _) =>
            {
                var rendered = filter.Render(new RenderArgs<Row>(collection.Object.DocumentSerializer, BsonSerializer.SerializerRegistry));
                Assert.Equal(new BsonDocument("_id", 2L), rendered);
                return new DeleteResult.Acknowledged(1);
            });
        Assert.Equal(1, await repository.DeleteManyAsync(r => r.Id == 2, default));
    }

    private Mock<IAsyncCursor<T>> ReturnBatch<T>(params T[] values)
    {
        var cursor = new Mock<IAsyncCursor<T>>();
        cursor.SetupSequence(c => c.MoveNextAsync(default)).ReturnsAsync(true).ReturnsAsync(false);
        cursor.SetupGet(c => c.Current).Returns(values);
        collection.Setup(c => c.AggregateAsync(It.IsAny<PipelineDefinition<Row, T>>(), It.IsAny<AggregateOptions>(), default))
            .ReturnsAsync(cursor.Object);
        return cursor;
    }

    [Fact]
    public async Task DistinctStopsReadingAsSoonAsProjectedPageIsFull()
    {
        var cursor = ReturnBatch("a", "a", "b", "c");
        var query = new Query<Row, string>(null, r => r.Label, limit: 1, offset: 1);
        Assert.Equal("b", Assert.Single(await repository.DistinctAsync(query, default)));
        cursor.Verify(c => c.MoveNextAsync(default), Times.Once);
        cursor.Verify(c => c.Dispose(), Times.Once);
    }

    [Fact]
    public async Task EntityDistinctReadsToEndForAnIncompletePage()
    {
        var cursor = ReturnBatch(rows[0], rows[0], rows[1]);
        var result = await repository.DistinctAsync(new Query<Row>(limit: 3), default);
        Assert.Equal(rows, result);
        cursor.Verify(c => c.MoveNextAsync(default), Times.Exactly(2));
    }

    [Fact]
    public async Task BinaryProjectionDeduplicatesEqualContentsBeforeSkipping()
    {
        ReturnBatch<byte[]>([1], [1], [2]);
        var query = new Query<Row, byte[]>(null, r => r.Payload, limit: 1, offset: 1);
        var result = await repository.DistinctAsync(query, default);
        Assert.Equal(new byte[] { 2 }, Assert.Single(result));
    }

    [Fact]
    public async Task PagedReadsPreserveTheDriverResults()
    {
        ReturnBatch(rows);
        var result = await repository.ToArrayAsync(r => r.Id > 0, null, 2, 1, default);
        Assert.Equal(rows, result);
        ReturnBatch("one");
        var query = new Query<Row, string>(null, r => r.Label, limit: 1);
        Assert.Equal("one", Assert.Single(await repository.ToArrayAsync(query, default)));
    }

    [Fact]
    public async Task SingleRejectsMultipleResultsAndDefaultOverloadsAcceptEmptyCursors()
    {
        ReturnBatch(rows);
        await Assert.ThrowsAsync<InvalidOperationException>(() => repository.SingleAsync(r => r.Id > 0, default).AsTask());
        ReturnBatch<Row>();
        Assert.Null(await repository.SingleOrDefaultAsync(r => r.Id == 0, default));
        ReturnBatch<Row>();
        Assert.Null(await repository.FirstOrDefaultAsync(default(CancellationToken)));
        ReturnBatch(rows[0]);
        Assert.Same(rows[0], await repository.FirstAsync(default(CancellationToken)));
    }

    [Fact]
    public async Task ProjectedTerminalOperationsReadTheProjectedType()
    {
        var query = new Query<Row, string>(null, r => r.Label, limit: 1);
        ReturnBatch("one");
        Assert.Equal("one", await repository.FirstAsync(query, default));
        ReturnBatch("two");
        Assert.Equal("two", await repository.SingleAsync(query, default));
        ReturnBatch<string>();
        Assert.Null(await repository.FirstOrDefaultAsync(query, default));
        ReturnBatch<string>();
        Assert.Null(await repository.SingleOrDefaultAsync(query, default));
    }

    [Fact]
    public async Task AggregatesReturnNullWhenNoRowsMatch()
    {
        ReturnBatch<BsonNull>();
        Assert.Null(await repository.MinAsync(r => r.Id, default));
        ReturnBatch<BsonNull>();
        Assert.Null(await repository.MaxAsync(r => r.Label, default));
    }

    [Fact]
    public async Task CountReturnsTheDriverCount()
    {
        ReturnBatch(5L);
        Assert.Equal(5, await repository.CountAsync(r => r.Id > 0, default));
    }

    [Fact]
    public async Task AggregatesReadTheResultAfterCheckingForAnEmptySource()
    {
        ReturnBatch(BsonNull.Value);
        ReturnBatch(3L);
        Assert.Equal(3L, await repository.MinAsync(r => r.Id, default));
        ReturnBatch(BsonNull.Value);
        ReturnBatch(8L);
        Assert.Equal(8L, await repository.MaxAsync(r => r.Id, default));
        ReturnBatch(BsonNull.Value);
        ReturnBatch("a");
        Assert.Equal("a", await repository.MinAsync(r => r.Label, default));
        ReturnBatch(BsonNull.Value);
        ReturnBatch("z");
        Assert.Equal("z", await repository.MaxAsync(r => r.Label, default));
    }

    [Fact]
    public async Task ProjectedAnyAndCountDoNotMaterializeTheProjection()
    {
        var query = new Query<Row, string>(r => r.Id > 1, r => r.Label, limit: 1, offset: 2);
        ReturnBatch<BsonNull>();
        Assert.False(await repository.AnyAsync(query, default));
        ReturnBatch(2L);
        Assert.Equal(2, await repository.CountAsync(query, default));
        ReturnBatch(BsonNull.Value);
        Assert.True(await repository.AnyAsync(r => r.Id > 1, default));
        ReturnBatch(BsonNull.Value);
        Assert.True(await repository.AnyAsync(default(CancellationToken)));
        ReturnBatch(4L);
        Assert.Equal(4, await repository.CountAsync(default(CancellationToken)));
    }

    [Fact]
    public async Task DeleteChecksTheSelectedIdAndOriginalPredicate()
    {
        ReturnBatch(rows[0]);
        collection.Setup(c => c.DeleteOneAsync(It.IsAny<FilterDefinition<Row>>(), default))
            .ReturnsAsync((FilterDefinition<Row> filter, CancellationToken _) =>
            {
                var rendered = filter.Render(new RenderArgs<Row>(collection.Object.DocumentSerializer, BsonSerializer.SerializerRegistry));
                Assert.Equal(1L, rendered["_id"].AsInt64);
                Assert.Equal("a", rendered["Label"].AsString);
                return new DeleteResult.Acknowledged(1);
            });
        Assert.Equal(1, await repository.DeleteAsync(r => r.Label == "a", default));
    }

    private sealed class CustomQuery : Query<Row>, IQuery<Row>
    {
        IQueryable<Row> IQuery<Row>.ApplyQuery(IQueryable<Row> source) => source.Where(r => r.Id == 2);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task MultiDeleteRestrictsWritesToSelectedIdsInTheSameSession(bool custom)
    {
        var cursor = new Mock<IAsyncCursor<Row>>();
        cursor.SetupSequence(c => c.MoveNextAsync(default)).ReturnsAsync(true).ReturnsAsync(false);
        cursor.SetupGet(c => c.Current).Returns([rows[1]]);
        collection.Setup(c => c.AggregateAsync(session.Object, It.IsAny<PipelineDefinition<Row, Row>>(),
            It.IsAny<AggregateOptions>(), default)).ReturnsAsync(cursor.Object);
        collection.Setup(c => c.DeleteManyAsync(session.Object, It.IsAny<FilterDefinition<Row>>(), null, default))
            .ReturnsAsync((IClientSessionHandle _, FilterDefinition<Row> filter, DeleteOptions _, CancellationToken _) =>
            {
                var rendered = filter.Render(new RenderArgs<Row>(collection.Object.DocumentSerializer, BsonSerializer.SerializerRegistry));
                Assert.Equal(2L, Assert.Single(rendered["_id"]["$in"].AsBsonArray).AsInt64);
                if (!custom)
                    Assert.Equal("a", rendered["Label"].AsString);
                return new DeleteResult.Acknowledged(1);
            });

        IQuery<Row> query = custom ? new CustomQuery() : new Query<Row>(r => r.Label == "a", limit: 1);
        Assert.Equal(1, await repository.DeleteManyAsync(query, default));
        session.Verify(s => s.CommitTransactionAsync(default), Times.Once);
    }

    [Fact]
    public async Task InsertFailureAbortsCallerTransactionAndPreservesException()
    {
        var error = new InvalidOperationException("Insert failed");
        collection.Setup(c => c.InsertOneAsync(session.Object, rows[0], null, default)).ThrowsAsync(error);
        await transactions.BeginTransactionIfNotExistsAsync(default);
        var thrown = await Assert.ThrowsAsync<InvalidOperationException>(() => repository.AddAsync(rows[0], default).AsTask());
        Assert.Same(error, thrown);
        session.Verify(s => s.AbortTransactionAsync(default), Times.Once);
        Assert.False(transactions.IsTransactionStarted);
    }
}
