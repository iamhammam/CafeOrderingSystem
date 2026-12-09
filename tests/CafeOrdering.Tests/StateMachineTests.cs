using CafeOrdering.Domain.Common;
using CafeOrdering.Domain.Enums;

namespace CafeOrdering.Tests;

/// <summary>
/// The expected transition tables are written out here independently of the implementation,
/// so any accidental change to a lifecycle is caught.
/// </summary>
public class StateMachineTests
{
    private static void AssertExactly<T>(StateMachine<T> machine, params (T From, T To)[] allowed) where T : struct, Enum
    {
        foreach (var from in Enum.GetValues<T>())
        foreach (var to in Enum.GetValues<T>())
        {
            var expected = allowed.Contains((from, to));
            Assert.True(machine.CanTransition(from, to) == expected,
                $"{machine.Name}: {from} -> {to} should be {(expected ? "allowed" : "forbidden")}.");
        }
    }

    [Fact]
    public void Table_lifecycle()
    {
        AssertExactly(Lifecycles.Table,
            (TableStatus.Available, TableStatus.Occupied),
            (TableStatus.Occupied, TableStatus.Billing),
            (TableStatus.Occupied, TableStatus.Closed),   // staff abandons an unused session
            (TableStatus.Billing, TableStatus.Occupied),  // customer re-opens ordering
            (TableStatus.Billing, TableStatus.Closed),
            (TableStatus.Closed, TableStatus.Available)); // only via staff reset
    }

    [Fact]
    public void Session_lifecycle()
    {
        AssertExactly(Lifecycles.Session,
            (SessionStatus.Active, SessionStatus.PaymentRequested),
            (SessionStatus.Active, SessionStatus.Expired),
            (SessionStatus.PaymentRequested, SessionStatus.Active),
            (SessionStatus.PaymentRequested, SessionStatus.Paid),
            (SessionStatus.Paid, SessionStatus.Expired));
    }

    [Fact]
    public void Order_lifecycle()
    {
        AssertExactly(Lifecycles.Order,
            (OrderStatus.Pending, OrderStatus.Preparing),
            (OrderStatus.Pending, OrderStatus.Cancelled),
            (OrderStatus.Preparing, OrderStatus.Ready),
            (OrderStatus.Preparing, OrderStatus.Cancelled),
            (OrderStatus.Ready, OrderStatus.Served),
            (OrderStatus.Ready, OrderStatus.Cancelled));
    }

    [Fact]
    public void Payment_lifecycle()
    {
        AssertExactly(Lifecycles.Payment,
            (PaymentStatus.Unpaid, PaymentStatus.PendingVerification),
            (PaymentStatus.Unpaid, PaymentStatus.Paid),
            (PaymentStatus.Unpaid, PaymentStatus.Failed),
            (PaymentStatus.PendingVerification, PaymentStatus.Paid),
            (PaymentStatus.PendingVerification, PaymentStatus.Failed),
            (PaymentStatus.Failed, PaymentStatus.Unpaid));
    }

    [Fact]
    public void Service_request_lifecycle()
    {
        AssertExactly(Lifecycles.ServiceRequest,
            (ServiceRequestStatus.Pending, ServiceRequestStatus.Acknowledged),
            (ServiceRequestStatus.Pending, ServiceRequestStatus.Resolved),
            (ServiceRequestStatus.Pending, ServiceRequestStatus.Cancelled),
            (ServiceRequestStatus.Acknowledged, ServiceRequestStatus.Resolved),
            (ServiceRequestStatus.Acknowledged, ServiceRequestStatus.Cancelled));
    }

    [Fact]
    public void Terminal_states()
    {
        Assert.True(Lifecycles.Session.IsTerminal(SessionStatus.Expired));
        Assert.True(Lifecycles.Payment.IsTerminal(PaymentStatus.Paid));
        Assert.True(Lifecycles.Order.IsTerminal(OrderStatus.Served));
        Assert.True(Lifecycles.Order.IsTerminal(OrderStatus.Cancelled));
        Assert.True(Lifecycles.ServiceRequest.IsTerminal(ServiceRequestStatus.Resolved));
        Assert.False(Lifecycles.Table.IsTerminal(TableStatus.Closed));
    }

    [Fact]
    public void Ensure_throws_a_typed_exception_with_a_stable_code()
    {
        var ex = Assert.Throws<InvalidStateTransitionException>(
            () => Lifecycles.Order.EnsureCanTransition(OrderStatus.Pending, OrderStatus.Served));

        Assert.Equal(DomainErrors.InvalidStateTransition, ex.Code);
        Assert.Equal("Order", ex.Machine);
        Assert.Equal("Pending", ex.From);
        Assert.Equal("Served", ex.To);
    }
}
