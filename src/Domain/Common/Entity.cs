using System.ComponentModel.DataAnnotations.Schema;
using CafeOrdering.Domain.Events;

namespace CafeOrdering.Domain.Common;

public abstract class Entity
{
    private readonly List<IDomainEvent> _domainEvents = new();

    public Guid Id { get; protected set; }

    /// <summary>Events raised by this entity since the last <see cref="ClearDomainEvents"/>. Infrastructure publishes them after SaveChanges.</summary>
    [NotMapped]
    public IReadOnlyCollection<IDomainEvent> DomainEvents => _domainEvents;

    protected void Raise(IDomainEvent domainEvent) => _domainEvents.Add(domainEvent);

    public void ClearDomainEvents() => _domainEvents.Clear();
}
