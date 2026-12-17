using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace RepoStack.EntityFrameworkCore.Tests;

public sealed class DependencyInjectionTests
{
    [Fact]
    public async Task ServicesShareContextWithinScopeAndOptionsWithinContainer()
    {
        var services = new ServiceCollection().AddScoped<DbContext>(_ => new TestContext());
        Assert.Same(services, services.AddRepoStackEntityFrameworkCore(true));
        await using var root = services.BuildServiceProvider(validateScopes: true);
        await using var first = root.CreateAsyncScope();
        await using var second = root.CreateAsyncScope();
        var scope = first.ServiceProvider;
        var options = scope.GetRequiredService<RepoStackOptions>();
        Assert.True(options.StartTransactionsBeforeAnyModification);
        Assert.Same(options, second.ServiceProvider.GetRequiredService<RepoStackOptions>());
        var manager = scope.GetRequiredService<ITransactionManager>();
        Assert.Same(manager, scope.GetRequiredService<ITransactionManager>());
        Assert.NotSame(manager, second.ServiceProvider.GetRequiredService<ITransactionManager>());
        var provider = scope.GetRequiredService<IProvider<Item>>();
        var repository = scope.GetRequiredService<IRepository<Item>>();
        Assert.NotSame(provider, scope.GetRequiredService<IProvider<Item>>());
        Assert.NotSame(repository, scope.GetRequiredService<IRepository<Item>>());

        await Assert.IsType<TestContext>(scope.GetRequiredService<DbContext>()).SeedAsync();
        await repository.AddAsync(new Item(), default);
        Assert.True(manager.IsTransactionStarted);
        Assert.Equal(5, await provider.CountAsync(default));
        await manager.RollbackTransactionIfExistsAsync();
        Assert.Equal(4, await provider.CountAsync(default));

        await using var other = new ServiceCollection().AddRepoStackEntityFrameworkCore().BuildServiceProvider();
        Assert.False(other.GetRequiredService<RepoStackOptions>().StartTransactionsBeforeAnyModification);
        Assert.True(options.StartTransactionsBeforeAnyModification);
    }
}
