using Books.Domain.Events;
using Microsoft.Extensions.Logging;
using MitMediator;

namespace Books.Application.UseCase.Genres;

/// <summary>
/// Logs genre domain event processing.
/// </summary>
internal sealed class GenreDomainEventHandler(ILogger<GenreDomainEventHandler> logger) :
    INotificationHandler<GenreCreatedDomainEvent>,
    INotificationHandler<GenreDeletedDomainEvent>
{
    /// <summary>
    /// Logs the <see cref="GenreCreatedDomainEvent"/> notification.
    /// </summary>
    /// <inheritdoc/>
    public ValueTask HandleAsync(GenreCreatedDomainEvent notification, CancellationToken cancellationToken)
    {
#pragma warning disable CA1848 // Use the LoggerMessage delegates
#pragma warning disable CA1873 // Avoid potentially expensive logging
        logger.LogInformation(
            "Domain event {EventName} processed for genre {GenreName}.",
            nameof(GenreCreatedDomainEvent),
            notification.Genre.GenreName);
#pragma warning restore CA1873 // Avoid potentially expensive logging
#pragma warning restore CA1848 // Use the LoggerMessage delegates
        return ValueTask.CompletedTask;
    }

    /// <summary>
    /// Logs the <see cref="GenreDeletedDomainEvent"/> notification.
    /// </summary>
    /// <inheritdoc/>
    public ValueTask HandleAsync(GenreDeletedDomainEvent notification, CancellationToken cancellationToken)
    {
#pragma warning disable CA1848 // Use the LoggerMessage delegates
#pragma warning disable CA1873 // Avoid potentially expensive logging
        logger.LogInformation(
            "Domain event {EventName} processed for genre {GenreName}.",
            nameof(GenreDeletedDomainEvent),
            notification.GenreName);
#pragma warning restore CA1873 // Avoid potentially expensive logging
#pragma warning restore CA1848 // Use the LoggerMessage delegates
        return ValueTask.CompletedTask;
    }
}
