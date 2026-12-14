using System.Data;
using System.Data.Common;
using Moq;
using Moq.Protected;

namespace RepoStack.Tests;

public sealed class RelationalBatchTests : IDisposable
{
    // Use the driver's command and parameter types, substituting only execution.
    private readonly DbConnection driver = new DriverConnection();
    private readonly Mock<DbConnection> connection = new();
    private readonly List<DbBatch> batches = [];
    private DataTableReader? results;

    public RelationalBatchTests()
    {
        connection.Protected().Setup<DbCommand>("CreateDbCommand").Returns(() => driver.CreateCommand());
        connection.Protected().Setup<DbBatch>("CreateDbBatch").Returns(CreateBatch);
    }

    private DbBatch CreateBatch()
    {
        var storage = driver.CreateBatch();
        batches.Add(storage);
        var batch = new Mock<DbBatch>();
        batch.Protected().SetupGet<DbBatchCommandCollection>("DbBatchCommands").Returns(storage.BatchCommands);
        batch.Protected().Setup<DbBatchCommand>("CreateDbBatchCommand").Returns(storage.CreateBatchCommand);
        batch.Setup(b => b.ExecuteNonQueryAsync(default)).ReturnsAsync(() => storage.BatchCommands.Count);
        batch.Protected().Setup<Task<DbDataReader>>("ExecuteDbDataReaderAsync",
            ItExpr.IsAny<CommandBehavior>(), ItExpr.IsAny<CancellationToken>())
            .Returns(() => Task.FromResult<DbDataReader>(results!));
        return batch.Object;
    }

    public void Dispose()
    {
        results?.Dispose();
        foreach (var batch in batches)
            batch.Dispose();
        driver.Dispose();
    }

    [Fact]
    public async Task ChunkingSkipsEmptyStatementsAndConvertsDatabaseNulls()
    {
        var statement = new Statement("UPDATE t SET name = @name", [("name", null)]);
        var commands = Enumerable.Repeat<Statement?>(statement, 129).Prepend(null);
        var count = await BatchExecutor.ExecuteAsync<object>(connection.Object, null, commands, false, default);

        Assert.Equal(129, count);
        Assert.Equal([128, 1], batches.Select(b => b.BatchCommands.Count));
        var command = batches[1].BatchCommands[0];
        Assert.Equal(statement.Sql, command.CommandText);
        Assert.Equal("name", command.Parameters[0].ParameterName);
        Assert.Equal(DBNull.Value, command.Parameters[0].Value);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task ExistenceCheckRequiresOneRowPerStatement(bool secondResult, bool secondRow)
    {
        using var first = new DataTable();
        first.Columns.Add("found", typeof(int));
        first.Rows.Add(1);
        using var second = first.Clone();
        if (secondRow)
            second.Rows.Add(1);
        results = secondResult ? new DataTableReader([first, second]) : new DataTableReader(first);
        var statement = new Statement("SELECT 1", []);
        var check = BatchExecutor.ExecuteAsync<object>(connection.Object, null, [statement, statement], true, default);
        if (secondRow)
            Assert.Equal(0, await check);
        else
            await Assert.ThrowsAsync<InvalidOperationException>(() => check.AsTask());
    }
}
