using System.Security.Cryptography;
using System.Text;
using CafeOrdering.Domain.Billing;
using CafeOrdering.Domain.Common;
using CafeOrdering.Domain.Enums;
using CafeOrdering.Domain.Events;
using CafeOrdering.Domain.Ordering;
using CafeOrdering.Domain.Service;

namespace CafeOrdering.Domain.Sessions;

/// <summary>
/// One customer sitting at a table. Created when a QR code is scanned on an Available table and
/// permanently Expired when staff completes &amp; resets the table. Mutations go through <c>Table</c>.
/// </summary>
public sealed class TableSession : Entity
{
    private readonly List<Order> _orders = new();
    private readonly List<ServiceRequest> _serviceRequests = new();

    private TableSession() { }

    public Guid TableId { get; private set; }
    public string SessionToken { get; private set; } = string.Empty;
    public SessionStatus Status { get; private set; }
    public DateTimeOffset StartedAt { get; private set; }
    public DateTimeOffset? EndedAt { get; private set; }
    public Guid? ResetByUserId { get; private set; }
    public SessionEndReason? EndReason { get; private set; }
    public Invoice? Invoice { get; private set; }

    public IReadOnlyCollection<Order> Orders => _orders;
    public IReadOnlyCollection<ServiceRequest> ServiceRequests => _serviceRequests;

    internal static TableSession Start(Guid tableId, string token, DateTimeOffset now)
    {
        SessionTokenPolicy.EnsureStrong(token);
        return new TableSession
        {
            Id = Guid.NewGuid(),
            TableId = tableId,
            SessionToken = token,
            Status = SessionStatus.Active,
            StartedAt = now
        };
    }

    /// <summary>
    /// Constant-time token check. An Expired session never accepts a token, so an old QR/session URL
    /// can never read or change anything after the table has been reset.
    /// </summary>
    public bool AcceptsToken(string? candidate)
    {
        if (Status == SessionStatus.Expired || string.IsNullOrEmpty(candidate)) return false;
        return CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(candidate),
            Encoding.UTF8.GetBytes(SessionToken));
    }

    public bool IsStale(DateTimeOffset now, TimeSpan maxAge) =>
        Status != SessionStatus.Expired && now - StartedAt > maxAge;

    /// <summary>Lines that will be billed: non-cancelled orders, non-cancelled items, at snapshot prices.</summary>
    public IReadOnlyList<PricedLine> BillableLines() =>
        _orders.Where(o => o.Status != OrderStatus.Cancelled)
               .SelectMany(o => o.Items.Where(i => !i.IsCancelled))
               .Select(i => new PricedLine(i.UnitPriceSnapshot, i.Quantity))
               .ToList();

    public bool HasUnfinishedOrders =>
        _orders.Any(o => o.Status is OrderStatus.Pending or OrderStatus.Preparing or OrderStatus.Ready);

    // ------------------------------------------------------------------ operations (via Table)

    internal Order PlaceOrder(IReadOnlyCollection<OrderLine> lines, DateTimeOffset now)
    {
        if (Status != SessionStatus.Active)
            throw new DomainException(DomainErrors.SessionNotActive, "Orders can only be placed while the session is active.");
        if (_orders.Count >= OrderingRules.MaxOrdersPerSession)
            throw Guard.Invalid($"A session can contain at most {OrderingRules.MaxOrdersPerSession} orders.");

        var order = Order.Create(this, lines, now);
        _orders.Add(order);
        return order;
    }

    internal ServiceRequest RequestService(ServiceRequestType type, string? note, DateTimeOffset now)
    {
        if (Status is not (SessionStatus.Active or SessionStatus.PaymentRequested))
            throw new DomainException(DomainErrors.SessionNotActive, "Service requests are only possible during an open session.");
        if (_serviceRequests.Any(r => r.IsOpen && r.Type == type))
            throw new DomainException(DomainErrors.DuplicateServiceRequest, "This request is already pending; staff has been notified.");

        var request = ServiceRequest.Create(Id, TableId, type, note, now);
        _serviceRequests.Add(request);
        return request;
    }

    /// <summary>Idempotent: if the bill was already requested, the existing invoice is returned unchanged.</summary>
    internal Invoice RequestBill(IPricingCalculator pricing, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(pricing);
        if (Status == SessionStatus.PaymentRequested && Invoice is not null) return Invoice;

        if (Status != SessionStatus.Active)
            throw new DomainException(DomainErrors.SessionNotActive, "The bill can only be requested for an active session.");

        var lines = BillableLines();
        if (lines.Count == 0)
            throw new DomainException(DomainErrors.NoBillableOrders, "There is nothing to pay yet.");

        var totals = pricing.Calculate(lines); // always computed from DB snapshots, never from the client
        Lifecycles.Session.EnsureCanTransition(Status, SessionStatus.PaymentRequested);

        if (Invoice is null) Invoice = Invoice.Create(Id, TableId, totals, now);
        else Invoice.Recalculate(totals);

        Status = SessionStatus.PaymentRequested;
        Raise(new BillRequested(TableId, Id, Invoice.Id, Invoice.TotalAmount, now));
        return Invoice;
    }

    internal void ReopenOrdering(DateTimeOffset now)
    {
        Lifecycles.Session.EnsureCanTransition(Status, SessionStatus.Active);
        if (Invoice is null) throw new DomainException(DomainErrors.SessionNotInBilling, "There is no bill to re-open.");

        Invoice.ResetForReopen(now); // throws if payment is already in progress / settled
        Status = SessionStatus.Active;
        Raise(new BillReopened(TableId, Id, Invoice.Id, now));
    }

    internal Invoice RequireInvoiceInBilling()
    {
        if (Status != SessionStatus.PaymentRequested || Invoice is null)
            throw new DomainException(DomainErrors.SessionNotInBilling, "The bill has not been requested for this session.");
        return Invoice;
    }

    internal void MarkPaid()
    {
        Lifecycles.Session.EnsureCanTransition(Status, SessionStatus.Paid);
        Status = SessionStatus.Paid;
    }

    internal void End(SessionEndReason reason, Guid userId, DateTimeOffset now)
    {
        Lifecycles.Session.EnsureCanTransition(Status, SessionStatus.Expired);
        Status = SessionStatus.Expired;
        EndedAt = now;
        EndReason = reason;
        ResetByUserId = userId;
    }
}
