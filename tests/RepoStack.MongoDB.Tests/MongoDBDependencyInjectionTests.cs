using System.Linq.Expressions;
using Microsoft.Extensions.DependencyInjection;
using MongoDB.Bson;
using MongoDB.Driver;

namespace RepoStack.MongoDB.Tests;

public sealed class MongoDBDependencyInjectionTests
{
    [Fact]
    public void DependencyInjectionRegistersMongoDBImplementations()
    {
        var services = new ServiceCollection()
            .AddRepoStackMongoDB(
                "mongodb://localhost:27017",
                "repostack-tests",
                options => options.CollectionNameResolver = type => $"test_{type.Name}");

        Assert.Contains(services, descriptor =>
            descriptor.ServiceType == typeof(IProvider<>) &&
            descriptor.ImplementationType == typeof(BaseMongoDBProvider<>));
        Assert.Contains(services, descriptor =>
            descriptor.ServiceType == typeof(IRepository<>) &&
            descriptor.ImplementationType == typeof(BaseMongoDBRepository<>));
        Assert.Contains(services, descriptor =>
            descriptor.ServiceType == typeof(ITransactionManager) &&
            descriptor.ImplementationFactory is not null &&
            descriptor.Lifetime == ServiceLifetime.Scoped);
    }

    [Fact]
    public void DependencyInjectionSharesOneScopedTransactionManager()
    {
        var services = new ServiceCollection();
        services.AddRepoStackMongoDB("mongodb://localhost:27017", "repostack-tests");

        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        var abstraction = scope.ServiceProvider.GetRequiredService<ITransactionManager>();
        var implementation = scope.ServiceProvider.GetRequiredService<MongoDBTransactionManager>();

        Assert.Same(implementation, abstraction);
        Assert.False(abstraction.IsTransactionStarted);
    }

    [Fact]
    public void DependencyInjectionUsesExistingMongoDatabase()
    {
        var database = new MongoClient("mongodb://localhost:27017")
            .GetDatabase("custom-database");
        var services = new ServiceCollection();
        services.AddRepoStackMongoDB(database);

        using var provider = services.BuildServiceProvider();
        Assert.Same(database, provider.GetRequiredService<IMongoDatabase>());
        Assert.NotNull(provider.GetRequiredService<IProvider<TestDocument>>());
        Assert.NotNull(provider.GetRequiredService<IRepository<TestDocument>>());
    }

    [Fact]
    public void OptionsUseEntityNameAsDefaultCollectionName()
    {
        var options = new MongoDBOptions();

        Assert.Equal(nameof(TestDocument), options.CollectionNameResolver(typeof(TestDocument)));
    }

    [Fact]
    public async Task RepositoryRejectsEmptyBatches()
    {
        var database = new MongoClient("mongodb://localhost:27017")
            .GetDatabase("repostack-tests");
        var repository = new BaseMongoDBRepository<TestDocument>(
            database,
            new MongoDBOptions(),
            new MongoDBTransactionManager(database.Client));

        await Assert.ThrowsAsync<ArgumentException>(() =>
            repository.AddManyAsync([], CancellationToken.None).AsTask());
        await Assert.ThrowsAsync<ArgumentException>(() =>
            repository.UpdateManyAsync([], CancellationToken.None).AsTask());
        await Assert.ThrowsAsync<ArgumentException>(() =>
            repository.UpsertManyAsync([], CancellationToken.None).AsTask());
    }

    [Fact]
    public async Task RepositoryRejectsAllBatchWritesWhenNoTransactionIsActive()
    {
        var database = new MongoClient("mongodb://localhost:27017").GetDatabase("repostack-tests");
        using var transactions = new MongoDBTransactionManager(database.Client);
        IRepository<TestDocument> repository = new BaseMongoDBRepository<TestDocument>(
            database, new MongoDBOptions(), transactions);
        var batch = new[] { new TestDocument { Id = ObjectId.GenerateNewId() } };
        (string Name, Func<Task> Execute)[] operations =
        [
            (nameof(repository.AddManyAsync), () => repository.AddManyAsync(batch, CancellationToken.None).AsTask()),
            (nameof(repository.UpdateManyAsync), () => repository.UpdateManyAsync(batch, CancellationToken.None).AsTask()),
            (nameof(repository.UpsertManyAsync), () => repository.UpsertManyAsync(batch, CancellationToken.None).AsTask()),
            (nameof(repository.DeleteManyAsync), () => repository.DeleteManyAsync(new Query<TestDocument>(), CancellationToken.None).AsTask())
        ];

        foreach (var (name, execute) in operations)
        {
            var error = await Assert.ThrowsAsync<NotSupportedException>(execute);
            Assert.Contains(name, error.Message);
        }

        Assert.False(transactions.IsTransactionStarted);
    }

    [Fact]
    public async Task DeleteDoesNotReadThePredicateOfAnAppliedCustomQuery()
    {
        var database = new MongoClient("mongodb://localhost:27017")
            .GetDatabase("repostack-tests");
        var repository = new RepositoryWithSelectedDocument(database);
        var query = new CustomDocumentQuery();
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            repository.DeleteAsync(query, cancellation.Token).AsTask());
        Assert.False(query.PredicateWasRead);
    }

    private sealed class RepositoryWithSelectedDocument(IMongoDatabase database)
        : BaseMongoDBRepository<TestDocument>(database, new MongoDBOptions(), new MongoDBTransactionManager(database.Client))
    {
        public override ValueTask<TestDocument> SingleAsync(
            IQuery<TestDocument> query,
            CancellationToken cancellationToken)
        {
            var documents = new[] { new TestDocument { Id = ObjectId.GenerateNewId() } };
            return ValueTask.FromResult(query.ApplyQuery(documents.AsQueryable()).Single());
        }
    }

    private sealed class CustomDocumentQuery : IQuery<TestDocument>
    {
        public bool PredicateWasRead { get; private set; }
        public Expression<Func<TestDocument, bool>>? Predicate
        {
            get
            {
                PredicateWasRead = true;
                return document => false;
            }
        }

        public int? Limit => null;
        public int? Offset => null;
        public IReadOnlyList<IQueryOrder<TestDocument>> Orderings => [];
        public IQueryable<TestDocument> ApplyQuery(IQueryable<TestDocument> source) => source;
    }

    private sealed class TestDocument
    {
        public ObjectId Id { get; init; }
    }
}
