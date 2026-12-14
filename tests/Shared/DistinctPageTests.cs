namespace RepoStack.Tests;

public sealed class DistinctPageTests
{
    private sealed class Projection
    {
        public required byte[] Payload { get; init; }
        public int Group;
    }

    [Fact]
    public void BinaryValuesUseContentEqualityAndDistinguishNullFromEmpty()
    {
        var page = new DistinctPage<byte[]?>(limit: 2, offset: 1, projection: true);
        Assert.False(page.Add(null));
        Assert.False(page.Add([]));
        Assert.False(page.Add(new byte[0]));
        Assert.True(page.Add([1]));
        var result = page.ToArray();
        Assert.Empty(result[0]!);
        Assert.Equal(new byte[] { 1 }, result[1]);
    }

    [Fact]
    public void BinaryColumnsParticipateInDtoEqualityAlongsideOtherFields()
    {
        var page = new DistinctPage<Projection>(limit: 2, offset: 1, projection: true);
        Assert.False(page.Add(new Projection { Payload = [1], Group = 1 }));
        Assert.False(page.Add(new Projection { Payload = [1], Group = 1 }));
        Assert.False(page.Add(new Projection { Payload = [2], Group = 1 }));
        Assert.True(page.Add(new Projection { Payload = [2], Group = 2 }));
        Assert.Equal([1, 2], page.ToArray().Select(p => p.Group));
    }
}
