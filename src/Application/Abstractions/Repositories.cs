using CafeOrdering.Domain.Events;
using CafeOrdering.Domain.Menu;
using CafeOrdering.Domain.Tables;
using CafeOrdering.Domain.Users;

namespace CafeOrdering.Application.Abstractions;

public interface IUnitOfWork
{
    /// <summary>Persists all changes, writes audit rows in the same transaction, then dispatches domain events.</summary>
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}

public sealed record PaymentReferenceLookup(Guid TableId, Guid SessionId, bool SessionExpired);

public interface ITableRepository
{
    /// <summary>Loads the table with its live (non-expired) session, orders, items, requests and invoice.</summary>
    Task<Table?> GetByCodeAsync(string tableCode, CancellationToken ct = default);
    Task<Table?> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<Table?> GetBySessionTokenAsync(string sessionToken, CancellationToken ct = default);
    Task<Table?> GetByOrderIdAsync(Guid orderId, CancellationToken ct = default);
    Task<Table?> GetByServiceRequestIdAsync(Guid serviceRequestId, CancellationToken ct = default);
    Task<PaymentReferenceLookup?> LookupPaymentReferenceAsync(string paymentReference, CancellationToken ct = default);
    Task<int> NextTableNumberAsync(CancellationToken ct = default);
    void Add(Table table);
    void Remove(Table table);
    /// <summary>True if the table has any session (active or historical).</summary>
    Task<bool> HasSessionsAsync(Guid tableId, CancellationToken ct = default);
    /// <summary>True if any session on the table has any order.</summary>
    Task<bool> HasOrdersAsync(Guid tableId, CancellationToken ct = default);
}

public interface IMenuRepository
{
    Task<IReadOnlyList<MenuItem>> GetByIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct = default);
    Task<MenuItem?> GetByIdAsync(Guid id, CancellationToken ct = default);
    void Add(MenuItem item);
}

public interface IUserRepository
{
    Task<User?> GetByIdAsync(Guid id, CancellationToken ct = default);
}

/// <summary>Phase 3 implements this with SignalR; Phase 2 only guarantees events are dispatched after a successful save.</summary>
public interface IDomainEventDispatcher
{
    Task DispatchAsync(IReadOnlyCollection<IDomainEvent> events, CancellationToken ct = default);
}
