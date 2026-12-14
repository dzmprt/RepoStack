global using BatchExecutor = RepoStack.PostgreSQL.RelationalBatch;
global using Statement = RepoStack.PostgreSQL.PostgreSqlCommand;
global using DriverConnection = Npgsql.NpgsqlConnection;
using Npgsql;
using RepoStack.PostgreSQL;

namespace RepoStack.Tests;

public sealed partial class RelationalProviderTests
{
    private readonly NpgsqlDataSource source = NpgsqlDataSource.Create("Host=localhost");
    private readonly PostgreSqlSession session;

    public RelationalProviderTests()
    {
        session = new PostgreSqlSession(source);
        transactions = new PostgreSQLTransactionManager(session);
        repository = new BasePostgreSQLRepository<Row>(new PostgreSqlOptions(), session, transactions);
    }

    public async Task DisposeAsync()
    {
        await session.DisposeAsync();
        await source.DisposeAsync();
    }

    [Fact]
    public async Task DisposingCommandTwiceReleasesGateOnce()
    {
        using var gate = new SemaphoreSlim(0, 1);
        var lease = new PostgreSqlCommandLease(new NpgsqlCommand(), gate);
        await lease.DisposeAsync();
        await lease.DisposeAsync();
        Assert.Equal(1, gate.CurrentCount);
    }

    [Fact]
    public void MutationSelectionsLockRowsAndParameterizeKeys()
    {
        var selection = builder.BuildDeleteSelection(r => r.Label == "filter");
        Assert.Contains("LIMIT 2", selection.Sql);
        Assert.Contains("FOR UPDATE", selection.Sql);
        Assert.Equal("filter", Assert.Single(selection.Parameters).Value);
        var update = builder.BuildUpdateLock(new Row { Id = 12 });
        Assert.Contains("FOR UPDATE", update.Sql);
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

    private static readonly Type ConnectionError = typeof(ObjectDisposedException);

    private IRepository<Row> CreateUnavailableRepository(ITransactionManager manager)
    {
        source.Dispose();
        return new BasePostgreSQLRepository<Row>(new PostgreSqlOptions(), session, manager);
    }

    private const string IntegralXor = "#";
    private readonly PostgreSqlQueryBuilder<Row> builder = new(new PostgreSqlMetadata<Row>(new PostgreSqlOptions()));

    private static void AssertMembershipParameters(long[] ids, Statement statement)
    {
        Assert.Equal(ids, statement.Parameters.Select(p => (long)p.Value!));
    }
}
