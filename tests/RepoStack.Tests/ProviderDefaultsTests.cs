using Moq;

namespace RepoStack.Tests;

public sealed class ProviderDefaultsTests
{
    public sealed record Row(long Id, string Name);

    [Fact]
    public async Task ConvenienceOverloadsPassFiltersOrderingAndCancellationToQueryMethods()
    {
        using var cancellation = new CancellationTokenSource();
        var token = cancellation.Token;
        var mock = new Mock<IProvider<Row>> { CallBase = true };
        var provider = mock.Object;
        var row = new Row(2, "second");
        var rows = new[] { new Row(1, "first"), row }.AsQueryable();
        IQueryOrder<Row>[] descending = [new QueryOrder<Row, long>(r => r.Id, true)];
        mock.Setup(p => p.ToArrayAsync(It.IsAny<IQuery<Row>>(), token))
            .Returns((IQuery<Row> q, CancellationToken _) => ValueTask.FromResult(q.ApplyQuery(rows).ToArray()));
        mock.Setup(p => p.FirstAsync(It.IsAny<IQuery<Row>>(), token))
            .Returns((IQuery<Row> q, CancellationToken _) => ValueTask.FromResult(q.ApplyQuery(rows).First()));
        mock.Setup(p => p.FirstOrDefaultAsync(It.IsAny<IQuery<Row>>(), token))
            .Returns((IQuery<Row> q, CancellationToken _) => ValueTask.FromResult(q.ApplyQuery(rows).FirstOrDefault()));
        mock.Setup(p => p.SingleAsync(It.IsAny<IQuery<Row>>(), token))
            .Returns((IQuery<Row> q, CancellationToken _) => ValueTask.FromResult(q.ApplyQuery(rows).Single()));
        mock.Setup(p => p.SingleOrDefaultAsync(It.IsAny<IQuery<Row>>(), token))
            .Returns((IQuery<Row> q, CancellationToken _) => ValueTask.FromResult(q.ApplyQuery(rows).SingleOrDefault()));
        mock.Setup(p => p.CountAsync(It.IsAny<IQuery<Row>>(), token))
            .Returns((IQuery<Row> q, CancellationToken _) => ValueTask.FromResult(q.ApplyQuery(rows).LongCount()));
        mock.Setup(p => p.AnyAsync(It.IsAny<IQuery<Row>>(), token))
            .Returns((IQuery<Row> q, CancellationToken _) => ValueTask.FromResult(q.ApplyQuery(rows).Any()));

        Assert.Equal(rows, await provider.ToArrayAsync(token));
        Assert.Equal([rows.First()], await provider.ToArrayAsync(null, descending, 1, 1, token));
        Assert.Equal(row, await provider.FirstAsync(r => r.Id == 2, token));
        Assert.Equal(row, await provider.FirstAsync(null, descending, 1, 1, token));
        Assert.Equal(row, await provider.FirstOrDefaultAsync(null, descending, 1, 1, token));
        Assert.Equal(row, await provider.FirstOrDefaultAsync(r => r.Id == 2, token));
        Assert.Equal(rows.First(), await provider.FirstAsync(token));
        Assert.Equal(rows.First(), await provider.FirstOrDefaultAsync(token));
        Assert.Equal(row, await provider.SingleAsync(r => r.Id == 2, token));
        Assert.Equal(row, await provider.SingleOrDefaultAsync(r => r.Id == 2, token));
        Assert.Equal(row, await provider.SingleOrDefaultAsync(r => r.Id == 2, descending, 1, 1, token));
        await Assert.ThrowsAsync<InvalidOperationException>(() => provider.SingleAsync(token).AsTask());
        await Assert.ThrowsAsync<InvalidOperationException>(() => provider.SingleOrDefaultAsync(token).AsTask());
        Assert.Equal(2, await provider.CountAsync(token));
        Assert.Equal(1, await provider.CountAsync(r => r.Id == 1, token));
        Assert.True(await provider.AnyAsync(token));
        Assert.False(await provider.AnyAsync(r => r.Id == 3, token));
    }

    [Fact]
    public async Task AggregateOverloadsForwardSelectorsWithUnrestrictedQueries()
    {
        var mock = new Mock<IProvider<Row>> { CallBase = true };
        System.Linq.Expressions.Expression<Func<Row, long>> id = row => row.Id;
        System.Linq.Expressions.Expression<Func<Row, string>> label = row => row.Name;
        var provider = mock.Object;
        await provider.MinAsync(id, default);
        await provider.MaxAsync(id, default);
        await provider.MinAsync(label, default);
        await provider.MaxAsync(label, default);
        mock.Verify(p => p.MinAsync(id, It.Is<IQuery<Row>>(q => Unrestricted(q)), default), Times.Once);
        mock.Verify(p => p.MaxAsync(id, It.Is<IQuery<Row>>(q => Unrestricted(q)), default), Times.Once);
        mock.Verify(p => p.MinAsync(label, It.Is<IQuery<Row>>(q => Unrestricted(q)), default), Times.Once);
        mock.Verify(p => p.MaxAsync(label, It.Is<IQuery<Row>>(q => Unrestricted(q)), default), Times.Once);
    }

    private static bool Unrestricted(IQuery<Row> q) =>
        q.Predicate == null && q.Limit == null && q.Offset == null && q.Orderings.Count == 0;
}
