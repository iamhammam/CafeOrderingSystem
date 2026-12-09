using CafeOrdering.Domain.Enums;

namespace CafeOrdering.Domain.Common;

/// <summary>The single source of truth for all lifecycle rules (also documented in docs/state-machines.md).</summary>
public static class Lifecycles
{
    /// Available -> Occupied -> Billing -> Closed -> Available.
    /// Extras: Billing -> Occupied (customer re-opens ordering), Occupied -> Closed (staff abandons an unused session).
    public static readonly StateMachine<TableStatus> Table = new("Table",
        (TableStatus.Available, TableStatus.Occupied),
        (TableStatus.Occupied, TableStatus.Billing),
        (TableStatus.Occupied, TableStatus.Closed),
        (TableStatus.Billing, TableStatus.Occupied),
        (TableStatus.Billing, TableStatus.Closed),
        (TableStatus.Closed, TableStatus.Available));

    /// Active -> PaymentRequested -> Paid -> Expired. Extras: PaymentRequested -> Active (re-open), Active -> Expired (abandon).
    public static readonly StateMachine<SessionStatus> Session = new("Session",
        (SessionStatus.Active, SessionStatus.PaymentRequested),
        (SessionStatus.Active, SessionStatus.Expired),
        (SessionStatus.PaymentRequested, SessionStatus.Active),
        (SessionStatus.PaymentRequested, SessionStatus.Paid),
        (SessionStatus.Paid, SessionStatus.Expired));

    /// Pending -> Preparing -> Ready -> Served; cancellable until served.
    public static readonly StateMachine<OrderStatus> Order = new("Order",
        (OrderStatus.Pending, OrderStatus.Preparing),
        (OrderStatus.Pending, OrderStatus.Cancelled),
        (OrderStatus.Preparing, OrderStatus.Ready),
        (OrderStatus.Preparing, OrderStatus.Cancelled),
        (OrderStatus.Ready, OrderStatus.Served),
        (OrderStatus.Ready, OrderStatus.Cancelled));

    /// Unpaid -> (PendingVerification) -> Paid | Failed; Failed -> Unpaid (retry). Paid is terminal.
    public static readonly StateMachine<PaymentStatus> Payment = new("Payment",
        (PaymentStatus.Unpaid, PaymentStatus.PendingVerification),
        (PaymentStatus.Unpaid, PaymentStatus.Paid),
        (PaymentStatus.Unpaid, PaymentStatus.Failed),
        (PaymentStatus.PendingVerification, PaymentStatus.Paid),
        (PaymentStatus.PendingVerification, PaymentStatus.Failed),
        (PaymentStatus.Failed, PaymentStatus.Unpaid));

    public static readonly StateMachine<ServiceRequestStatus> ServiceRequest = new("ServiceRequest",
        (ServiceRequestStatus.Pending, ServiceRequestStatus.Acknowledged),
        (ServiceRequestStatus.Pending, ServiceRequestStatus.Resolved),
        (ServiceRequestStatus.Pending, ServiceRequestStatus.Cancelled),
        (ServiceRequestStatus.Acknowledged, ServiceRequestStatus.Resolved),
        (ServiceRequestStatus.Acknowledged, ServiceRequestStatus.Cancelled));
}
