using Books.Domain;
using Microsoft.EntityFrameworkCore;
using MitMediator;
using RepoStack;
using RepoStack.EntityFrameworkCore;

namespace Books.Infrastructure;

public sealed class BookRepository(
    DbContext dbContext,
    ITransactionManager transactionManager,
    RepoStackOptions options,
    IMediator mediator)
    : EntityFrameworkCoreRepository<Book>(dbContext, transactionManager, options)
{
    public override ValueTask OnBeforeStateChangeAsync(IReadOnlyList<Book> entities, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (entities.Count > 100)
        {
            throw new ArgumentException("A batch can contain at most 100 books.");
        }

        return ValueTask.CompletedTask;
    }

    public override async ValueTask OnAfterStateChangeAsync(IReadOnlyList<Book> entities, CancellationToken cancellationToken)
    {
        var events = entities.SelectMany(book => book.DomainEvents).ToArray();

        foreach (var book in entities)
        {
            book.ClearDomainEvents();
        }

        foreach (var domainEvent in events)
        {
            await mediator.PublishAsync((dynamic)domainEvent, cancellationToken);
        }
    }
}
