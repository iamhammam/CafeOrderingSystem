using CafeOrdering.Domain.Common;
using CafeOrdering.Domain.Enums;
using CafeOrdering.Domain.Events;

namespace CafeOrdering.Tests;

public class ServiceRequestTests
{
    private static readonly DateTimeOffset T0 = Cafe.T0;
    private readonly Cafe _c = new();

    private CafeOrdering.Domain.Tables.Table Seated()
    {
        var table = _c.NewTable();
        _c.StartSession(table);
        return table;
    }

    [Fact]
    public void Guest_can_call_staff_without_ordering_anything()
    {
        var table = Seated();

        var request = table.RequestService(ServiceRequestType.CallStaff, null, T0);

        Assert.Equal(ServiceRequestStatus.Pending, request.Status);
        Assert.Equal(table.Id, request.TableId);
        Assert.Equal(table.CurrentSession!.Id, request.SessionId);
        Assert.True(request.IsOpen);
        var e = Assert.Single(request.DomainEvents.OfType<ServiceRequested>());
        Assert.Equal(ServiceRequestType.CallStaff, e.Type);
    }

    [Fact]
    public void The_same_open_request_cannot_be_spammed_but_other_types_are_fine()
    {
        var table = Seated();
        table.RequestService(ServiceRequestType.Water, null, T0);

        Cafe.FailsWith(DomainErrors.DuplicateServiceRequest, () => table.RequestService(ServiceRequestType.Water, null, T0));
        table.RequestService(ServiceRequestType.Napkins, null, T0);

        Assert.Equal(2, table.CurrentSession!.ServiceRequests.Count);
    }

    [Fact]
    public void Staff_acknowledges_and_resolves_and_the_guest_may_ask_again()
    {
        var table = Seated();
        var request = table.RequestService(ServiceRequestType.Water, null, T0);

        request.Acknowledge(_c.Staff, T0.AddMinutes(1));
        Assert.Equal(ServiceRequestStatus.Acknowledged, request.Status);
        Assert.Equal(_c.Staff.Id, request.HandledByStaffId);

        request.Resolve(_c.Staff, T0.AddMinutes(2));
        Assert.Equal(ServiceRequestStatus.Resolved, request.Status);
        Assert.Equal(T0.AddMinutes(2), request.ResolvedAt);
        Assert.False(request.IsOpen);

        table.RequestService(ServiceRequestType.Water, null, T0.AddMinutes(30)); // allowed again
        Assert.Equal(2, table.CurrentSession!.ServiceRequests.Count);
    }

    [Fact]
    public void Baristas_do_not_handle_floor_requests()
    {
        var request = Seated().RequestService(ServiceRequestType.CallStaff, null, T0);
        Cafe.FailsWith(DomainErrors.Forbidden, () => request.Acknowledge(_c.Barista, T0));
        Cafe.FailsWith(DomainErrors.Forbidden, () => request.Resolve(_c.Barista, T0));
        Assert.Equal(ServiceRequestStatus.Pending, request.Status);
    }

    [Fact]
    public void Closed_requests_cannot_be_reopened_or_cancelled()
    {
        var request = Seated().RequestService(ServiceRequestType.CallStaff, null, T0);
        request.Resolve(_c.Staff, T0);

        Assert.Throws<InvalidStateTransitionException>(() => request.Resolve(_c.Staff, T0));
        Assert.Throws<InvalidStateTransitionException>(() => request.Acknowledge(_c.Staff, T0));
        Assert.Throws<InvalidStateTransitionException>(() => request.Cancel(T0));
    }

    [Fact]
    public void Guest_can_withdraw_a_pending_request()
    {
        var table = Seated();
        var request = table.RequestService(ServiceRequestType.CallStaff, null, T0);

        request.Cancel(T0.AddMinutes(1));

        Assert.Equal(ServiceRequestStatus.Cancelled, request.Status);
        table.RequestService(ServiceRequestType.CallStaff, null, T0.AddMinutes(2));
    }

    [Fact]
    public void Other_needs_a_note_and_notes_are_limited()
    {
        var table = Seated();
        Cafe.FailsWith(DomainErrors.Validation, () => table.RequestService(ServiceRequestType.Other, null, T0));
        Cafe.FailsWith(DomainErrors.Validation, () => table.RequestService(ServiceRequestType.CallStaff, new string('x', 201), T0));

        var ok = table.RequestService(ServiceRequestType.Other, "High chair please", T0);
        Assert.Equal("High chair please", ok.Note);
    }

    [Fact]
    public void Requests_work_while_billing_but_not_after_payment_or_without_a_session()
    {
        var (table, _, _) = _c.TableInBilling();
        table.RequestService(ServiceRequestType.CallStaff, null, T0.AddMinutes(40));

        table.ChoosePaymentMethod(PaymentMethod.Cash, T0.AddMinutes(41));
        table.ConfirmCashPayment(_c.Staff, T0.AddMinutes(42));
        Cafe.FailsWith(DomainErrors.SessionNotActive, () => table.RequestService(ServiceRequestType.Water, null, T0.AddMinutes(43)));

        Cafe.FailsWith(DomainErrors.NoCurrentSession, () => _c.NewTable().RequestService(ServiceRequestType.Water, null, T0));
    }
}
