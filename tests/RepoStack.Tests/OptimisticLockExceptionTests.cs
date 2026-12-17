using Xunit;

namespace RepoStack.Tests;

public sealed class OptimisticLockExceptionTests
{
    [Fact]
    public void ConflictIdentifiesEntityAndCanBeCaughtAcrossEntityTypes()
    {
        OptimisticLockException error = new OptimisticLockException<Customer>();
        Assert.Equal("Optimistic lock conflict for Customer.", error.Message);
    }

    private sealed class Customer;
}
