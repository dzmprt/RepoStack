global using BatchExecutor = RepoStack.SqlServer.RelationalBatch;
global using Statement = RepoStack.SqlServer.SqlServerCommand;
global using DriverConnection = Microsoft.Data.SqlClient.SqlConnection;
using Microsoft.Data.SqlClient;
using RepoStack.SqlServer;

namespace RepoStack.Tests;

public sealed partial class RelationalProviderTests
{
    private readonly SqlServerSession session = new(string.Empty);

    public RelationalProviderTests()
    {
        transactions = new SqlServerTransactionManager(session);
        repository = new BaseSqlServerRepository<Row>(new SqlServerOptions(), session, transactions);
    }

    public Task DisposeAsync() => session.DisposeAsync().AsTask();

    [Fact]
    public async Task DisposingCommandTwiceReleasesGateOnce()
    {
        using var gate = new SemaphoreSlim(0, 1);
        var lease = new SqlServerCommandLease(new SqlCommand(), gate);
        await lease.DisposeAsync();
        await lease.DisposeAsync();
        Assert.Equal(1, gate.CurrentCount);
    }

    [Fact]
    public void MutationSelectionsLockRowsAndParameterizeKeys()
    {
        var selection = builder.BuildDeleteSelection(r => r.Label == "filter");
        Assert.Contains("TOP (2)", selection.Sql);
        Assert.Contains("UPDLOCK", selection.Sql);
        Assert.Equal("filter", Assert.Single(selection.Parameters).Value);
        var update = builder.BuildUpdateLock(new Row { Id = 12 });
        Assert.Contains("UPDLOCK", update.Sql);
        Assert.Equal(12L, Assert.Single(update.Parameters).Value);
        Assert.Contains("WHERE", update.Sql);
    }

    [Fact]
    public void UnorderedDistinctOnlyAddsDistinctToTheUnfilteredSource()
    {
        var command = builder.BuildDistinct(new Query<Row>());
        Assert.Contains("SELECT DISTINCT", command.Sql);
        Assert.Contains(builder.BuildUnfiltered().Sql, command.Sql);
        Assert.Empty(command.Parameters);
    }

    private static readonly Type ConnectionError = typeof(InvalidOperationException);

    private IRepository<Row> CreateUnavailableRepository(ITransactionManager manager) =>
        new BaseSqlServerRepository<Row>(new SqlServerOptions(), session, manager);

    private const string IntegralXor = "^";
    private readonly SqlServerQueryBuilder<Row> builder = new(new SqlServerMetadata<Row>(new SqlServerOptions()));

    private static void AssertMembershipParameters(long[] ids, Statement statement)
    {
        Assert.Contains("OPENJSON", statement.Sql);
        Assert.Equal(System.Text.Json.JsonSerializer.Serialize(ids), Assert.Single(statement.Parameters).Value);
    }
}
