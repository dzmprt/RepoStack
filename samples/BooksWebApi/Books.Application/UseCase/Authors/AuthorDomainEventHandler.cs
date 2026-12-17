using Books.Domain.Events;
using Microsoft.Extensions.Logging;
using MitMediator;

namespace Books.Application.UseCase.Authors;

/// <summary>
/// Logs author domain event processing.
/// </summary>
internal sealed class AuthorDomainEventHandler(ILogger<AuthorDomainEventHandler> logger) :
    INotificationHandler<AuthorCreatedDomainEvent>,
    INotificationHandler<AuthorUpdatedDomainEvent>,
    INotificationHandler<AuthorDeletedDomainEvent>
{
    /// <summary>
    /// Logs the <see cref="AuthorCreatedDomainEvent"/> notification.
    /// </summary>
    /// <inheritdoc/>
    public ValueTask HandleAsync(AuthorCreatedDomainEvent notification, CancellationToken cancellationToken)
    {
#pragma warning disable CA1873, CA1848 // Use the LoggerMessage delegates
        logger.LogInformation(
            "Domain event {EventName} processed for author {AuthorId}.",
            nameof(AuthorCreatedDomainEvent),
            notification.Author.AuthorId);
#pragma warning restore CA1873, CA1848  // Use the LoggerMessage delegates
        return ValueTask.CompletedTask;
    }

    /// <summary>
    /// Logs the <see cref="AuthorUpdatedDomainEvent"/> notification.
    /// </summary>
    /// <inheritdoc/>
    public ValueTask HandleAsync(AuthorUpdatedDomainEvent notification, CancellationToken cancellationToken)
    {
#pragma warning disable CA1873, CA1848  // Use the LoggerMessage delegates
        logger.LogInformation(
            "Domain event {EventName} processed for author {AuthorId}.",
            nameof(AuthorUpdatedDomainEvent),
            notification.Author.AuthorId);
#pragma warning restore CA1873, CA1848  // Use the LoggerMessage delegates
        return ValueTask.CompletedTask;
    }

    /// <summary>
    /// Logs the <see cref="AuthorDeletedDomainEvent"/> notification.
    /// </summary>
    /// <inheritdoc/>
    public ValueTask HandleAsync(AuthorDeletedDomainEvent notification, CancellationToken cancellationToken)
    {
#pragma warning disable CA1873, CA1848  // Use the LoggerMessage delegates
        logger.LogInformation(
            "Domain event {EventName} processed for author {AuthorId}.",
            nameof(AuthorDeletedDomainEvent),
            notification.AuthorId);
#pragma warning restore CA1873, CA1848  // Use the LoggerMessage delegates
        return ValueTask.CompletedTask;
    }
}
