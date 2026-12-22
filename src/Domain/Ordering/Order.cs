using CafeOrdering.Domain.Authorization;
using CafeOrdering.Domain.Common;
using CafeOrdering.Domain.Enums;
using CafeOrdering.Domain.Events;
using CafeOrdering.Domain.Sessions;
using CafeOrdering.Domain.Users;

namespace CafeOrdering.Domain.Ordering;

public sealed class Order : Entity
{
    private readonly List<OrderItem> _items = new();

    private Order() { }

    public Guid SessionId { get; private set; }
    public TableSession Session { get; private set; } = null!;
    public OrderStatus Status { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? PreparingStartedAt { get; private set; }
    public DateTimeOffset? ReadyAt { get; private set; }
    public DateTimeOffset? ServedAt { get; private set; }
    public DateTimeOffset? CancelledAt { get; private set; }
    public Guid? PreparedByBaristaId { get; private set; }
    public Guid? ServedByStaffId { get; private set; }
    public Guid? CancelledByUserId { get; private set; }
    public string? CancelReason { get; private set; }

    public IReadOnlyCollection<OrderItem> Items => _items;

    /// <summary>Total of items that are not cancelled; 0 for a cancelled order.</summary>
    public decimal SubTotal => Status == OrderStatus.Cancelled ? 0m : _items.Where(i => !i.IsCancelled).Sum(i => i.LineTotal);

    /// <summary>Time from order creation until the barista marked it Ready.</summary>
    public TimeSpan? PreparationTime => ReadyAt - CreatedAt;

    /// <summary>Time from Ready until a staff member served it (service delay).</summary>
    public TimeSpan? ServiceDelay => ServedAt - ReadyAt;

    internal static Order Create(TableSession session, IReadOnlyCollection<OrderLine> lines, DateTimeOffset now)
    {
        if (lines is null || lines.Count == 0) throw Guard.Invalid("An order must contain at least one item.");
        if (lines.Count > OrderingRules.MaxLinesPerOrder)
            throw Guard.Invalid($"An order can contain at most {OrderingRules.MaxLinesPerOrder} lines.");

        var order = new Order
        {
            Id = Guid.NewGuid(),
            Session = session,
            SessionId = session.Id,
            Status = OrderStatus.Pending,
            CreatedAt = now
        };
        foreach (var line in lines)
        {
            ArgumentNullException.ThrowIfNull(line);
            order._items.Add(OrderItem.Create(order, line.Item, line.Quantity, line.Notes));
        }
        order.Raise(new OrderPlaced(session.TableId, session.Id, order.Id, now));
        return order;
    }

    // ------------------------------------------------------------ kitchen / floor flow

    public void StartPreparing(User actor, DateTimeOffset now)
    {
        actor.EnsureCan(Permission.PrepareOrders);
        EnsureSessionNotExpired();
        Transition(OrderStatus.Preparing, actor.Id, null, now);
        PreparingStartedAt = now;
        PreparedByBaristaId = actor.Id;
    }

    public void MarkReady(User actor, DateTimeOffset now)
    {
        actor.EnsureCan(Permission.PrepareOrders);
        EnsureSessionNotExpired();
        Transition(OrderStatus.Ready, actor.Id, null, now);
        ReadyAt = now;
    }

    public void MarkServed(User actor, DateTimeOffset now)
    {
        actor.EnsureCan(Permission.ServeOrders);
        EnsureSessionNotExpired();
        Transition(OrderStatus.Served, actor.Id, null, now);
        ServedAt = now;
        ServedByStaffId = actor.Id;
    }

    // ------------------------------------------------------------ cancellation (audited)

    public void Cancel(User actor, string reason, DateTimeOffset now)
    {
        actor.EnsureCan(Permission.CancelOrders);
        EnsureBillNotRequested();
        var clean = Guard.NotBlank(reason, "Reason", 200);
        CancelInternal(actor.Id, clean, now);
    }

    /// <summary>
    /// Force-cancels an order regardless of session state. Only a manager can do this.
    /// Used when force-stopping a table session to clear pending kitchen orders.
    /// </summary>
    public void ForceCancel(User actor, string reason, DateTimeOffset now)
    {
        actor.EnsureCan(Permission.ManageTables);
        var clean = Guard.NotBlank(reason, "Reason", 200);
        CancelInternal(actor.Id, clean, now);
    }

    public void CancelItem(User actor, Guid orderItemId, string reason, DateTimeOffset now)
    {
        actor.EnsureCan(Permission.CancelOrders);
        EnsureBillNotRequested();
        var clean = Guard.NotBlank(reason, "Reason", 200);

        if (Status is not (OrderStatus.Pending or OrderStatus.Preparing))
            throw new DomainException(DomainErrors.InvalidStateTransition, "Items can only be cancelled while the order is Pending or Preparing.");

        var item = _items.FirstOrDefault(i => i.Id == orderItemId && !i.IsCancelled)
                   ?? throw Guard.Invalid("Order item not found or already cancelled.");

        item.Cancel(actor.Id, clean, now);
        Raise(new OrderItemCancelled(Session.TableId, SessionId, Id, item.Id, actor.Id, clean, now));

        if (_items.All(i => i.IsCancelled))
            CancelInternal(actor.Id, "All items cancelled", now);
    }

    private void CancelInternal(Guid actorId, string reason, DateTimeOffset now)
    {
        Transition(OrderStatus.Cancelled, actorId, reason, now);
        CancelledAt = now;
        CancelledByUserId = actorId;
        CancelReason = reason;
    }

    // ------------------------------------------------------------ helpers

    private void Transition(OrderStatus next, Guid? actorId, string? reason, DateTimeOffset now)
    {
        Lifecycles.Order.EnsureCanTransition(Status, next);
        var from = Status;
        Status = next;
        Raise(new OrderStatusChanged(Session.TableId, SessionId, Id, from, next, actorId, reason, now));
    }

    private void EnsureSessionNotExpired()
    {
        if (Session.Status == SessionStatus.Expired)
            throw new DomainException(DomainErrors.SessionExpired, "The session has ended.");
    }

    /// <summary>Cancelling changes the bill, so it is only allowed while the session is Active (re-open ordering first).</summary>
    private void EnsureBillNotRequested()
    {
        if (Session.Status != SessionStatus.Active)
            throw new DomainException(DomainErrors.SessionNotActive, "Orders can only be cancelled while the session is active (re-open ordering first).");
    }
}
