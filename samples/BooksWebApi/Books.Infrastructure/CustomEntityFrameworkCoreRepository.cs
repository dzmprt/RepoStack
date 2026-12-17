using Books.Domain;
using Microsoft.EntityFrameworkCore;
using MitMediator;
using RepoStack;
using RepoStack.EntityFrameworkCore;

namespace Books.Infrastructure;

public class CustomEntityFrameworkCoreRepository<TEntity>(
        DbContext dbContext,
        ITransactionManager transactionManager,
        RepoStackOptions options,
        IMediator mediator)
    : EntityFrameworkCoreRepository<TEntity>(dbContext, transactionManager, options) where TEntity : class
{
    public override async ValueTask OnAfterStateChangeAsync(IReadOnlyList<TEntity> entities, CancellationToken cancellationToken)
    {
        var domainEntities = entities
            .OfType<DomainEntity>()
            .Where(e => e.DomainEvents.Count > 0)
            .ToArray();

        var domainEvents = domainEntities
            .SelectMany(e => e.DomainEvents)
            .ToArray();

        foreach (var entity in domainEntities)
        {
            entity.ClearDomainEvents();
        }

        foreach (var domainEvent in domainEvents)
        {
            await mediator.PublishAsync(
                (dynamic)domainEvent,
                cancellationToken);
        }
    }
}
