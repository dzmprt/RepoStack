using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json.Serialization;
using MitMediator;

namespace Books.Domain;

/// <summary>
/// Base type for domain entities that raise domain events.
/// </summary>
public abstract class DomainEntity
{
    /// <summary>
    /// Domain model version.
    /// </summary>
    public int Version { get; private set; }

    /// <summary>
    /// Gets the version before the first change to this instance, or null if it has not changed.
    /// </summary>
    [NotMapped]
    [JsonIgnore]
    public int? PrevVersion { get; private set; }

    private readonly List<INotification> _domainEvents = [];

    /// <summary>
    /// Domain events waiting to be published.
    /// </summary>
    [JsonIgnore]
    public IReadOnlyCollection<INotification> DomainEvents => _domainEvents.AsReadOnly();

    /// <summary>
    /// Captures the original version on the first change and increments the current version.
    /// </summary>
    protected void IncrementVersion()
    {
        PrevVersion ??= Version;
        Version++;
    }

    /// <summary>
    /// Adds a domain event to the entity.
    /// </summary>
    protected void AddDomainEvent(INotification domainEvent)
    {
        _domainEvents.Add(domainEvent);
    }

    /// <summary>
    /// Removes all pending domain events after publication.
    /// </summary>
    public void ClearDomainEvents()
    {
        _domainEvents.Clear();
    }
}
