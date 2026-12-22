using System.Security.Cryptography;
using System.Text;
using CafeOrdering.Domain.Authorization;
using CafeOrdering.Domain.Billing;
using CafeOrdering.Domain.Common;
using CafeOrdering.Domain.Enums;
using CafeOrdering.Domain.Events;
using CafeOrdering.Domain.Ordering;
using CafeOrdering.Domain.Service;
using CafeOrdering.Domain.Sessions;
using CafeOrdering.Domain.Users;

namespace CafeOrdering.Domain.Tables;

/// <summary>
/// Aggregate root for the whole table lifecycle. Every operation that changes the table, its session or its
/// invoice goes through here, so the three state machines can never drift apart:
///
///   Table:   Available -> Occupied -> Billing -> Closed -> Available
///   Session: Active    -> PaymentRequested -> Paid -> Expired
///
/// A customer can never close a table: only <see cref="CompleteAndReset"/> (staff/manager) ends a paid session.
/// </summary>
public sealed class Table : Entity
{
    public const int JoinPinLength = 6;

    private readonly List<TableSession> _sessions = new();

    private Table() { }

    /// <summary>Unguessable slug printed in the QR code (e.g. /t/k3p9x2m7qa4b). It is NOT a session token.</summary>
    public string TableCode { get; private set; } = string.Empty;
    public int TableNumber { get; private set; }
    public string Zone { get; private set; } = string.Empty;
    public Guid? AssignedStaffId { get; private set; }
    public TableStatus Status { get; private set; }
    public bool IsDisabled { get; private set; }

    /// <summary>
    /// Rotating join PIN of the current/next guest. Staff can read it out so a companion may join an Occupied table.
    /// Rotated on every reset so a previous guest can never reuse it.
    /// </summary>
    public string CurrentSessionSecret { get; private set; } = string.Empty;

    public IReadOnlyCollection<TableSession> Sessions => _sessions;

    /// <summary>The single non-expired session, if any. Returns the most recently started session.</summary>
    public TableSession? CurrentSession =>
        _sessions
            .Where(s => s.Status != SessionStatus.Expired)
            .OrderByDescending(s => s.StartedAt)
            .FirstOrDefault();

    public static Table Create(string tableCode, int tableNumber, string zone, string joinPin, Guid? assignedStaffId = null)
    {
        if (tableNumber < 1 || tableNumber > 9999) throw Guard.Invalid("Table number must be between 1 and 9999.");
        EnsureValidTableCode(tableCode);
        EnsureValidPin(joinPin);

        return new Table
        {
            Id = Guid.NewGuid(),
            TableCode = tableCode,
            TableNumber = tableNumber,
            Zone = Guard.NotBlank(zone, "Zone", 50),
            AssignedStaffId = assignedStaffId,
            Status = TableStatus.Available,
            CurrentSessionSecret = joinPin
        };
    }

    // ------------------------------------------------------------------ management

    public void AssignStaff(User actor, User? staff, DateTimeOffset now)
    {
        actor.EnsureCan(Permission.ManageTables);
        if (staff is not null && (!staff.IsActive || staff.Role == UserRole.Barista))
            throw Guard.Invalid("Only active staff members or managers can be assigned to a table.");

        var previous = AssignedStaffId;
        AssignedStaffId = staff?.Id;
        if (previous != AssignedStaffId)
            Raise(new TableStaffAssigned(Id, previous, AssignedStaffId, actor.Id, now));
    }

    /// <summary>
    /// Disables (archives) a table so it can no longer start new sessions, while preserving all sessions,
    /// orders and invoices for audit and sales records. Only a manager can do this.
    /// </summary>
    public void Disable(User actor, DateTimeOffset now)
    {
        actor.EnsureCan(Permission.ManageTables);
        if (IsDisabled) return; // idempotent
        IsDisabled = true;
        Raise(new TableDisabled(Id, actor.Id, now));
    }

    /// <summary>
    /// Re-enables a previously disabled table. Only a manager can do this.
    /// </summary>
    public void Enable(User actor, DateTimeOffset now)
    {
        actor.EnsureCan(Permission.ManageTables);
        if (!IsDisabled) return; // idempotent
        IsDisabled = false;
        Raise(new TableEnabled(Id, actor.Id, now));
    }

    /// <summary>
    /// Permanently deletes a table. Blocked when the table has any session (active or historical) or any
    /// order — use <see cref="Disable"/> instead to preserve audit and sales records.
    /// </summary>
    public void Delete(User actor, DateTimeOffset now)
    {
        actor.EnsureCan(Permission.ManageTables);
        if (_sessions.Count > 0)
            throw new DomainException(DomainErrors.TableHasSessions,
                $"Table {TableNumber} has {_sessions.Count} session(s). Disable it instead to preserve records.");
        if (_sessions.SelectMany(s => s.Orders).Any())
            throw new DomainException(DomainErrors.TableHasOrders,
                $"Table {TableNumber} has orders. Disable it instead to preserve records.");
        Raise(new TableDeleted(Id, actor.Id, now));
    }

    // ------------------------------------------------------------------ session start (QR scan)

    /// <summary>
    /// Called when a guest scans the table QR. Only an Available table can start a session; an Occupied table
    /// refuses (nothing about the running session is exposed) until staff resets it.
    /// </summary>
    public TableSession StartSession(string sessionToken, DateTimeOffset now)
    {
        if (IsDisabled)
            throw new DomainException(DomainErrors.TableDisabled,
                $"Table {TableNumber} is disabled and cannot start new sessions.");

        if (Status != TableStatus.Available)
            throw new DomainException(DomainErrors.TableNotAvailable,
                $"Table {TableNumber} is {Status}. A new session can only start after staff resets the table.");

        var session = TableSession.Start(Id, sessionToken, now); // validates token strength
        _sessions.Add(session);
        TransitionTo(TableStatus.Occupied, now);
        Raise(new SessionStarted(Id, session.Id, now));
        return session;
    }

    /// <summary>
    /// Validates a join PIN for this table. Works when table is Available (guest scanning QR to start session)
    /// or Occupied (companion joining existing session). Returns false if candidate is null/empty.
    /// </summary>
    public bool VerifyJoinPin(string? candidate)
    {
        if (string.IsNullOrEmpty(candidate)) return false;
        // Allow PIN verification for Available tables (starting new session) and Occupied tables (companion joining)
        if (Status != TableStatus.Available && Status != TableStatus.Occupied) return false;
        return CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(candidate),
            Encoding.UTF8.GetBytes(CurrentSessionSecret));
    }

    // ------------------------------------------------------------------ customer operations

    public Order PlaceOrder(IReadOnlyCollection<OrderLine> lines, DateTimeOffset now) =>
        RequireLiveSession().PlaceOrder(lines, now);

    public ServiceRequest RequestService(ServiceRequestType type, string? note, DateTimeOffset now) =>
        RequireLiveSession().RequestService(type, note, now);

    public Invoice RequestBill(IPricingCalculator pricing, DateTimeOffset now)
    {
        var session = RequireLiveSession();
        if (session.Status == SessionStatus.PaymentRequested) return session.RequestBill(pricing, now); // idempotent

        Lifecycles.Table.EnsureCanTransition(Status, TableStatus.Billing);
        var invoice = session.RequestBill(pricing, now);
        TransitionTo(TableStatus.Billing, now);
        return invoice;
    }

    /// <summary>Customer wants another item after asking for the bill. Only possible while no payment is in progress.</summary>
    public void ReopenOrdering(DateTimeOffset now)
    {
        var session = RequireLiveSession();
        Lifecycles.Table.EnsureCanTransition(Status, TableStatus.Occupied);
        session.ReopenOrdering(now);
        TransitionTo(TableStatus.Occupied, now);
    }

    public void ChoosePaymentMethod(PaymentMethod method, DateTimeOffset now) =>
        RequireLiveSession().RequireInvoiceInBilling().ChooseMethod(method, now);

    public void AttachGatewayReference(string reference) =>
        RequireLiveSession().RequireInvoiceInBilling().AttachGatewayReference(reference);

    // ------------------------------------------------------------------ settlement (staff / gateway)

    public void ConfirmCashPayment(User actor, DateTimeOffset now)
    {
        var session = RequireLiveSession();
        if (session.Status == SessionStatus.Paid || session.Invoice?.PaymentStatus == PaymentStatus.Paid)
            throw new InvalidStateTransitionException(
                nameof(TableSession), session.Status.ToString(), SessionStatus.PaymentRequested.ToString());

        session.RequireInvoiceInBilling().ConfirmCash(actor, now);
        OnInvoicePaid(session, now);
    }

    public void ConfirmCliQPayment(User actor, string? transferReference, DateTimeOffset now)
    {
        var session = RequireLiveSession();
        session.RequireInvoiceInBilling().ConfirmCliQ(actor, transferReference, now);
        OnInvoicePaid(session, now);
    }

    public void RejectCliQPayment(User actor, string reason, DateTimeOffset now) =>
        RequireLiveSession().RequireInvoiceInBilling().RejectCliQ(actor, reason, now);

    /// <summary>Staff cancels a stuck card attempt so the customer can switch method or re-open ordering.</summary>
    public void CancelVisaAttempt(User actor)
    {
        actor.EnsureCan(Permission.ConfirmPayments);
        RequireLiveSession().RequireInvoiceInBilling().ClearGatewayAttempt();
    }

    /// <summary>Verified, idempotent gateway callback. On success the table moves to Closed ("paid via Visa").</summary>
    public GatewayApplyResult ApplyVisaGatewayResult(GatewayPaymentResult result, DateTimeOffset now)
    {
        var session = RequireLiveSession();
        var invoice = session.Invoice ?? throw new DomainException(DomainErrors.SessionNotInBilling, "No invoice exists for this session.");

        var outcome = invoice.ApplyGatewayResult(result, now);
        if (outcome == GatewayApplyResult.Applied && invoice.PaymentStatus == PaymentStatus.Paid)
            OnInvoicePaid(session, now);
        return outcome;
    }

    private void OnInvoicePaid(TableSession session, DateTimeOffset now)
    {
        session.MarkPaid();
        TransitionTo(TableStatus.Closed, now);
    }

    // ------------------------------------------------------------------ complete & reset (staff only)

    /// <summary>
    /// Staff closes a session that has been paid and is in Closed status. Rotates the join PIN and makes the table Available.
    /// </summary>
    public void CompleteAndReset(User actor, string newJoinPin, DateTimeOffset now)
    {
        actor.EnsureCan(Permission.ResetTables);
        var session = RequireLiveSession();

        if (Status != TableStatus.Closed)
            throw new DomainException(DomainErrors.InvalidStateTransition, "Only a closed (paid) table can be completed and reset.");

        EnsureValidPin(newJoinPin);
        EnsurePinRotated(newJoinPin);

        session.End(SessionEndReason.Completed, actor.Id, now);
        CurrentSessionSecret = newJoinPin;
        TransitionTo(TableStatus.Available, now);
        Raise(new TableReset(Id, session.Id, SessionEndReason.Completed, actor.Id, now));
    }

    /// <summary>
    /// Forcibly stops a table session even if it is open (Occupied, Billing, etc.). Only a manager can do this.
    /// Force-cancels all unfinished orders and rotates the join PIN, making the table Available immediately.
    /// </summary>
    public void ForceStopSession(User actor, string newJoinPin, DateTimeOffset now)
    {
        actor.EnsureCan(Permission.ManageTables);
        var session = CurrentSession;
        if (session is null)
            return; // no session to stop

        // Force-cancel all unfinished orders (Pending, Preparing, Ready) so they disappear from kitchen
        foreach (var order in session.Orders.Where(o => o.Status is OrderStatus.Pending or OrderStatus.Preparing or OrderStatus.Ready))
        {
            order.ForceCancel(actor, "Force stopped by manager", now);
        }

        // End the session
        session.End(SessionEndReason.Completed, actor.Id, now);
        CurrentSessionSecret = newJoinPin;
        Status = TableStatus.Available;
        Raise(new TableReset(Id, session.Id, SessionEndReason.Completed, actor.Id, now));
    }

    /// <summary>
    /// Staff closes a session nobody ordered anything in (guest left / scanned by mistake).
    /// Refused when there is anything to pay: money can never silently disappear.
    /// </summary>
    public void AbandonSession(User actor, string newJoinPin, DateTimeOffset now)
    {
        actor.EnsureCan(Permission.ResetTables);
        var session = RequireLiveSession();

        if (Status != TableStatus.Occupied)
            throw new DomainException(DomainErrors.InvalidStateTransition, "Only an occupied table (before billing) can be abandoned.");
        if (session.BillableLines().Count > 0)
            throw new DomainException(DomainErrors.UnpaidOrdersExist, "This session has unpaid orders; it must be paid before the table is reset.");
        if (session.HasUnfinishedOrders)
            throw new DomainException(DomainErrors.UnfinishedOrders, "Cancel all open orders first.");
        EnsureValidPin(newJoinPin);
        EnsurePinRotated(newJoinPin);

        session.End(SessionEndReason.Abandoned, actor.Id, now);
        CurrentSessionSecret = newJoinPin;
        TransitionTo(TableStatus.Closed, now);
        TransitionTo(TableStatus.Available, now);
        Raise(new TableReset(Id, session.Id, SessionEndReason.Abandoned, actor.Id, now));
    }

    // ------------------------------------------------------------------ helpers

    private TableSession RequireLiveSession() =>
        CurrentSession ?? throw new DomainException(DomainErrors.NoCurrentSession, "There is no active session at this table.");

    private void TransitionTo(TableStatus next, DateTimeOffset now)
    {
        Lifecycles.Table.EnsureCanTransition(Status, next);
        var from = Status;
        Status = next;
        Raise(new TableStatusChanged(Id, from, next, now));
    }

    private void EnsurePinRotated(string newPin)
    {
        if (string.Equals(newPin, CurrentSessionSecret, StringComparison.Ordinal))
            throw Guard.Invalid("The new join PIN must differ from the previous one.");
    }

    private static void EnsureValidPin(string? pin)
    {
        if (pin is null || pin.Length != JoinPinLength || !pin.All(char.IsAsciiDigit))
            throw Guard.Invalid($"Join PIN must be exactly {JoinPinLength} digits.");
    }

    private static void EnsureValidTableCode(string? code)
    {
        if (code is null || code.Length < 8 || code.Length > 32 || !code.All(c => char.IsAsciiLetterOrDigit(c) && !char.IsAsciiLetterUpper(c)))
            throw Guard.Invalid("Table code must be 8-32 lowercase letters/digits.");
    }
}
