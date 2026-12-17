using Books.Domain.Events;
using Microsoft.Extensions.Logging;
using MitMediator;

namespace Books.Application.UseCase.Books;

/// <summary>
/// Logs book domain event processing.
/// </summary>
internal sealed class BookDomainEventHandler(ILogger<BookDomainEventHandler> logger) :
    INotificationHandler<BookCreatedDomainEvent>,
    INotificationHandler<BookUpdatedDomainEvent>,
    INotificationHandler<BookDeletedDomainEvent>
{
    /// <summary>
    /// Logs the <see cref="BookCreatedDomainEvent"/> notification.
    /// </summary>
    /// <inheritdoc/>
    public ValueTask HandleAsync(BookCreatedDomainEvent notification, CancellationToken cancellationToken)
    {
#pragma warning disable CA1848 // Use the LoggerMessage delegates
#pragma warning disable CA1873 // Avoid potentially expensive logging
        logger.LogInformation(
            "Domain event {EventName} processed for book {BookId}.",
            nameof(BookCreatedDomainEvent),
            notification.Book.BookId);
#pragma warning restore CA1873 // Avoid potentially expensive logging
#pragma warning restore CA1848 // Use the LoggerMessage delegates
        return ValueTask.CompletedTask;
    }

    /// <summary>
    /// Logs the <see cref="BookUpdatedDomainEvent"/> notification.
    /// </summary>
    /// <inheritdoc/>
    public ValueTask HandleAsync(BookUpdatedDomainEvent notification, CancellationToken cancellationToken)
    {
#pragma warning disable CA1873 // Avoid potentially expensive logging
#pragma warning disable CA1848 // Use the LoggerMessage delegates
        logger.LogInformation(
            "Domain event {EventName} processed for book {BookId}.",
            nameof(BookUpdatedDomainEvent),
            notification.Book.BookId);
#pragma warning restore CA1848 // Use the LoggerMessage delegates
#pragma warning restore CA1873 // Avoid potentially expensive logging
        return ValueTask.CompletedTask;
    }

    /// <summary>
    /// Logs the <see cref="BookDeletedDomainEvent"/> notification.
    /// </summary>
    /// <inheritdoc/>
    public ValueTask HandleAsync(BookDeletedDomainEvent notification, CancellationToken cancellationToken)
    {
#pragma warning disable CA1873 // Avoid potentially expensive logging
#pragma warning disable CA1848 // Use the LoggerMessage delegates
        logger.LogInformation(
            "Domain event {EventName} processed for book {BookId}.",
            nameof(BookDeletedDomainEvent),
            notification.BookId);
#pragma warning restore CA1848 // Use the LoggerMessage delegates
#pragma warning restore CA1873 // Avoid potentially expensive logging
        return ValueTask.CompletedTask;
    }
}
