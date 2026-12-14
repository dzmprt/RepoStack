using RepoStack;
using TestAll.Web.Models;

namespace TestAll.Web.Data;

public sealed record BackendContext(
    IProvider<Book> Provider,
    IRepository<Book> Repository,
    ITransactionManager Transactions);

public sealed class BackendResolver(IServiceProvider services)
{
    public BackendContext Resolve(string key) =>
        new(
            services.GetRequiredKeyedService<IProvider<Book>>(key),
            services.GetRequiredKeyedService<IRepository<Book>>(key),
            services.GetRequiredKeyedService<ITransactionManager>(key));
}
