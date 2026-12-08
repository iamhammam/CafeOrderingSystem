using CafeOrdering.Application.Auditing;
using CafeOrdering.Domain.Audit;
using CafeOrdering.Domain.Billing;
using CafeOrdering.Domain.Enums;
using CafeOrdering.Domain.Events;

namespace CafeOrdering.Tests;

public class AuditTrailTests
{
    private static readonly DateTimeOffset T0 = Cafe.T0;
    private readonly Cafe _c = new();

    private static List<AuditLog> Logs(IEnumerable<IDomainEvent> events) =>
        events.Select(AuditTrailMapper.Map).OfType<AuditLog>().ToList();

    [Fact]
    public void Reset_confirm_payment_and_cancel_are_all_audited_with_actor_and_target()
    {
        var (table, _, order) = _c.TableWithOrder();
        var extra = table.PlaceOrder(Cafe.Lines((_c.Cake, 1)), T0.AddMinutes(2));
        extra.Cancel(_c.Staff, "Guest changed mind", T0.AddMinutes(3));
        _c.ServeFully(order);
        table.RequestBill(_c.Pricing, T0.AddMinutes(20));
        table.ChoosePaymentMethod(PaymentMethod.Cash, T0.AddMinutes(21));
        table.ConfirmCashPayment(_c.Staff, T0.AddMinutes(22));
        table.CompleteAndReset(_c.Manager, _c.NewPin(table), T0.AddMinutes(25));

        var logs = Logs(Cafe.AllEvents(table));

        var cancel = Assert.Single(logs, l => l.Action == AuditActions.OrderCancel);
        Assert.Equal(_c.Staff.Id, cancel.ActorId);
        Assert.Equal(extra.Id, cancel.EntityId);
        Assert.Contains("Guest changed mind", cancel.Details);

        var pay = Assert.Single(logs, l => l.Action == AuditActions.PaymentConfirm);
        Assert.Equal(_c.Staff.Id, pay.ActorId);
        Assert.Equal(AuditActorType.User, pay.ActorType);
        Assert.Contains("Cash", pay.Details);

        var reset = Assert.Single(logs, l => l.Action == AuditActions.TableReset);
        Assert.Equal(_c.Manager.Id, reset.ActorId);
        Assert.Equal(table.Id, reset.EntityId);
        Assert.Equal("Table", reset.EntityType);
    }

    [Fact]
    public void Item_cancellation_and_cliq_rejection_are_audited()
    {
        var table = _c.NewTable();
        _c.StartSession(table);
        var order = table.PlaceOrder(Cafe.Lines((_c.Latte, 1), (_c.Cake, 1)), T0);
        order.CancelItem(_c.Staff, order.Items.First().Id, "Allergy", T0);
        table.RequestBill(_c.Pricing, T0.AddMinutes(5));
        table.ChoosePaymentMethod(PaymentMethod.CliQ, T0.AddMinutes(6));
        table.RejectCliQPayment(_c.Staff, "No transfer", T0.AddMinutes(7));

        var logs = Logs(Cafe.AllEvents(table));

        Assert.Single(logs, l => l.Action == AuditActions.OrderItemCancel);
        var reject = Assert.Single(logs, l => l.Action == AuditActions.PaymentReject);
        Assert.Equal(_c.Staff.Id, reject.ActorId);
    }

    [Fact]
    public void Visa_settlement_is_attributed_to_the_gateway_not_to_a_person()
    {
        var (table, _, _) = _c.TableInBilling();
        table.ChoosePaymentMethod(PaymentMethod.Visa, T0.AddMinutes(31));
        var invoice = table.CurrentSession!.Invoice!;
        table.ApplyVisaGatewayResult(new GatewayPaymentResult("evt_1", "pay_1", invoice.TotalAmount, invoice.Currency, true), T0.AddMinutes(32));

        var log = Assert.Single(Logs(Cafe.AllEvents(table)), l => l.Action == AuditActions.PaymentGatewaySettled);

        Assert.Equal(AuditActorType.Gateway, log.ActorType);
        Assert.Null(log.ActorId);
    }

    [Fact]
    public void Abandoned_tables_are_audited_separately_from_completed_ones()
    {
        var table = _c.NewTable();
        _c.StartSession(table);
        table.AbandonSession(_c.Staff, _c.NewPin(table), T0.AddMinutes(1));

        Assert.Single(Logs(Cafe.AllEvents(table)), l => l.Action == AuditActions.TableAbandon);
    }

    [Fact]
    public void Price_menu_role_and_assignment_changes_are_audited()
    {
        var table = _c.NewTable();
        table.AssignStaff(_c.Manager, _c.Staff, T0);
        _c.Latte.ChangePrice(_c.Manager, 2.750m, T0);
        _c.Latte.SetAvailability(_c.Barista, false, T0);
        _c.Staff.ChangeRole(_c.Manager, UserRole.Barista, T0);
        _c.Staff.SetActive(_c.Manager, false, T0);

        var actions = Logs(table.DomainEvents)
            .Concat(Logs(_c.Latte.DomainEvents))
            .Concat(Logs(_c.Staff.DomainEvents))
            .Select(l => l.Action)
            .ToHashSet();

        Assert.Contains(AuditActions.TableAssignStaff, actions);
        Assert.Contains(AuditActions.MenuPriceChange, actions);
        Assert.Contains(AuditActions.MenuAvailabilityChange, actions);
        Assert.Contains(AuditActions.UserRoleChange, actions);
        Assert.Contains(AuditActions.UserActivationChange, actions);
    }

    [Fact]
    public void Price_change_details_hold_old_and_new_values()
    {
        _c.Latte.ChangePrice(_c.Manager, 2.750m, T0);

        var log = Assert.Single(Logs(_c.Latte.DomainEvents));

        Assert.Equal(_c.Manager.Id, log.ActorId);
        Assert.Equal(_c.Latte.Id, log.EntityId);
        Assert.Contains("2.5", log.Details);
        Assert.Contains("2.75", log.Details);
    }

    [Fact]
    public void Routine_events_are_not_audit_noise()
    {
        var (table, _, order) = _c.TableWithOrder();
        _c.ServeFully(order);
        table.RequestService(ServiceRequestType.Water, null, T0);

        Assert.Empty(Logs(Cafe.AllEvents(table)));
    }
}
