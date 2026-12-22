using CafeOrdering.Domain.Common;
using CafeOrdering.Domain.Enums;
using CafeOrdering.Domain.Events;
using CafeOrdering.Domain.Ordering;

namespace CafeOrdering.Tests;

public class OrderTests
{
    private static readonly DateTimeOffset T0 = Cafe.T0;
    private readonly Cafe _c = new();

    // ------------------------------------------------------------------ placing orders

    [Fact]
    public void Order_items_snapshot_the_price_so_later_menu_changes_never_touch_old_orders()
    {
        var table = _c.NewTable();
        _c.StartSession(table);
        var first = table.PlaceOrder(Cafe.Lines((_c.Latte, 2)), T0);

        _c.Latte.ChangePrice(_c.Manager, 3.000m, T0.AddMinutes(1));
        var second = table.PlaceOrder(Cafe.Lines((_c.Latte, 1)), T0.AddMinutes(2));

        Assert.Equal(2.500m, first.Items.Single().UnitPriceSnapshot);
        Assert.Equal(3.000m, second.Items.Single().UnitPriceSnapshot);
        Assert.Equal("Latte", first.Items.Single().ItemNameSnapshot);
        Assert.Equal(8.000m, first.SubTotal + second.SubTotal); // 5.000 + 3.000
    }

    [Fact]
    public void New_orders_start_pending_and_announce_themselves_to_the_kitchen()
    {
        var table = _c.NewTable();
        _c.StartSession(table);

        var order = table.PlaceOrder(Cafe.Lines((_c.Latte, 1), (_c.Cake, 2)), T0);

        Assert.Equal(OrderStatus.Pending, order.Status);
        Assert.Equal(2, order.Items.Count);
        Assert.Equal(table.CurrentSession!.Id, order.SessionId);
        var placed = Assert.Single(order.DomainEvents.OfType<OrderPlaced>());
        Assert.Equal(table.Id, placed.TableId);
    }

    [Fact]
    public void Unavailable_items_cannot_be_ordered()
    {
        var table = _c.NewTable();
        _c.StartSession(table);
        _c.Cake.SetAvailability(_c.Barista, false, T0);

        Cafe.FailsWith(DomainErrors.MenuItemUnavailable, () => table.PlaceOrder(Cafe.Lines((_c.Latte, 1), (_c.Cake, 1)), T0));

        Assert.Empty(table.CurrentSession!.Orders); // all-or-nothing
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-3)]
    [InlineData(21)]
    public void Quantity_must_be_between_1_and_20(int qty)
    {
        var table = _c.NewTable();
        _c.StartSession(table);
        Cafe.FailsWith(DomainErrors.Validation, () => table.PlaceOrder(Cafe.Lines((_c.Latte, qty)), T0));
        Assert.Empty(table.CurrentSession!.Orders);
    }

    [Fact]
    public void An_order_needs_at_least_one_line_and_at_most_thirty()
    {
        var table = _c.NewTable();
        _c.StartSession(table);

        Cafe.FailsWith(DomainErrors.Validation, () => table.PlaceOrder(Array.Empty<OrderLine>(), T0));
        var tooMany = Enumerable.Range(0, 31).Select(_ => new OrderLine(_c.Latte, 1)).ToList();
        Cafe.FailsWith(DomainErrors.Validation, () => table.PlaceOrder(tooMany, T0));

        var maxLines = Enumerable.Range(0, 30).Select(_ => new OrderLine(_c.Latte, 1)).ToList();
        Assert.Equal(30, table.PlaceOrder(maxLines, T0).Items.Count);
    }

    [Fact]
    public void Notes_are_trimmed_limited_and_free_of_control_characters()
    {
        var table = _c.NewTable();
        _c.StartSession(table);

        var ok = table.PlaceOrder(new[] { new OrderLine(_c.Latte, 1, "  oat milk, no sugar  ") }, T0);
        var blank = table.PlaceOrder(new[] { new OrderLine(_c.Latte, 1, "   ") }, T0);

        Assert.Equal("oat milk, no sugar", ok.Items.Single().Notes);
        Assert.Null(blank.Items.Single().Notes);
        Cafe.FailsWith(DomainErrors.Validation, () => table.PlaceOrder(new[] { new OrderLine(_c.Latte, 1, new string('x', 201)) }, T0));
        Cafe.FailsWith(DomainErrors.Validation, () => table.PlaceOrder(new[] { new OrderLine(_c.Latte, 1, "bad\u0007char") }, T0));
        Assert.Equal(2, table.CurrentSession!.Orders.Count);
    }

    [Fact]
    public void A_session_cannot_be_flooded_with_orders()
    {
        var table = _c.NewTable();
        _c.StartSession(table);
        for (var i = 0; i < OrderingRules.MaxOrdersPerSession; i++)
            table.PlaceOrder(Cafe.Lines((_c.Latte, 1)), T0.AddSeconds(i));

        Cafe.FailsWith(DomainErrors.Validation, () => table.PlaceOrder(Cafe.Lines((_c.Latte, 1)), T0.AddMinutes(10)));
    }

    // ------------------------------------------------------------------ kitchen / floor flow

    [Fact]
    public void Barista_prepares_and_staff_serves_with_full_traceability()
    {
        var (_, _, order) = _c.TableWithOrder(); // created at T0+1min

        order.StartPreparing(_c.Barista, T0.AddMinutes(2));
        Assert.Equal(OrderStatus.Preparing, order.Status);
        Assert.Equal(_c.Barista.Id, order.PreparedByBaristaId);

        order.MarkReady(_c.Barista, T0.AddMinutes(6));
        Assert.Equal(OrderStatus.Ready, order.Status);
        Assert.Equal(TimeSpan.FromMinutes(5), order.PreparationTime);

        order.MarkServed(_c.Staff, T0.AddMinutes(8));
        Assert.Equal(OrderStatus.Served, order.Status);
        Assert.Equal(_c.Staff.Id, order.ServedByStaffId);
        Assert.Equal(T0.AddMinutes(8), order.ServedAt);
        Assert.Equal(TimeSpan.FromMinutes(2), order.ServiceDelay);

        var path = order.DomainEvents.OfType<OrderStatusChanged>().Select(e => (e.From, e.To)).ToList();
        Assert.Equal(new[]
        {
            (OrderStatus.Pending, OrderStatus.Preparing),
            (OrderStatus.Preparing, OrderStatus.Ready),
            (OrderStatus.Ready, OrderStatus.Served)
        }, path);
    }

    [Fact]
    public void Ready_event_carries_the_table_so_the_assigned_staff_member_can_be_alerted()
    {
        var (table, _, order) = _c.TableWithOrder();
        table.AssignStaff(_c.Manager, _c.Staff, T0);
        order.StartPreparing(_c.Barista, T0.AddMinutes(2));
        order.MarkReady(_c.Barista, T0.AddMinutes(5));

        var ready = order.DomainEvents.OfType<OrderStatusChanged>().Single(e => e.To == OrderStatus.Ready);

        Assert.Equal(table.Id, ready.TableId);
        Assert.Equal(table.AssignedStaffId, _c.Staff.Id);
    }

    [Fact]
    public void Roles_are_enforced_on_every_step()
    {
        var (_, _, order) = _c.TableWithOrder();

        Cafe.FailsWith(DomainErrors.Forbidden, () => order.StartPreparing(_c.Staff, T0));
        order.StartPreparing(_c.Barista, T0);
        Cafe.FailsWith(DomainErrors.Forbidden, () => order.MarkReady(_c.Staff, T0));
        order.MarkReady(_c.Barista, T0);
        Cafe.FailsWith(DomainErrors.Forbidden, () => order.MarkServed(_c.Barista, T0));
        order.MarkServed(_c.Manager, T0); // managers can do everything
        Assert.Equal(OrderStatus.Served, order.Status);
    }

    [Fact]
    public void Steps_cannot_be_skipped_or_repeated()
    {
        var (_, _, order) = _c.TableWithOrder();

        Assert.Throws<InvalidStateTransitionException>(() => order.MarkReady(_c.Barista, T0));   // Pending -> Ready
        Assert.Throws<InvalidStateTransitionException>(() => order.MarkServed(_c.Staff, T0));    // Pending -> Served
        order.StartPreparing(_c.Barista, T0);
        Assert.Throws<InvalidStateTransitionException>(() => order.StartPreparing(_c.Barista, T0));
        Assert.Throws<InvalidStateTransitionException>(() => order.MarkServed(_c.Staff, T0));    // Preparing -> Served
        order.MarkReady(_c.Barista, T0);
        order.MarkServed(_c.Staff, T0);
        Assert.Throws<InvalidStateTransitionException>(() => order.MarkServed(_c.Staff, T0));
    }

    [Fact]
    public void Orders_of_an_expired_session_are_frozen()
    {
        var (table, _, order) = _c.TableWithOrder();
        order.Cancel(_c.Staff, "Guest left", T0.AddMinutes(2));
        table.AbandonSession(_c.Staff, _c.NewPin(table), T0.AddMinutes(3));

        Cafe.FailsWith(DomainErrors.SessionExpired, () => order.StartPreparing(_c.Barista, T0.AddMinutes(4)));
    }

    // ------------------------------------------------------------------ cancellation

    [Fact]
    public void Staff_can_cancel_a_pending_order_with_a_reason_and_it_leaves_the_bill()
    {
        var (table, _, order) = _c.TableWithOrder();

        order.Cancel(_c.Staff, "Out of milk", T0.AddMinutes(3));

        Assert.Equal(OrderStatus.Cancelled, order.Status);
        Assert.Equal(_c.Staff.Id, order.CancelledByUserId);
        Assert.Equal("Out of milk", order.CancelReason);
        Assert.Equal(0m, order.SubTotal);
        Assert.Empty(table.CurrentSession!.BillableLines());
    }

    [Fact]
    public void Cancelling_needs_permission_a_reason_and_a_cancellable_state()
    {
        var (_, _, order) = _c.TableWithOrder();

        Cafe.FailsWith(DomainErrors.Forbidden, () => order.Cancel(_c.Barista, "x", T0));
        Cafe.FailsWith(DomainErrors.Validation, () => order.Cancel(_c.Staff, "  ", T0));
        Assert.Equal(OrderStatus.Pending, order.Status);

        _c.ServeFully(order);
        Assert.Throws<InvalidStateTransitionException>(() => order.Cancel(_c.Staff, "Too late", T0));
    }

    [Fact]
    public void Cancelling_is_blocked_once_the_bill_was_requested()
    {
        var (_, _, order) = _c.TableInBilling();
        Cafe.FailsWith(DomainErrors.SessionNotActive, () => order.Cancel(_c.Staff, "Changed my mind", T0.AddMinutes(40)));
    }

    [Fact]
    public void Cancelling_one_item_reduces_the_bill_and_cancelling_all_cancels_the_order()
    {
        var table = _c.NewTable();
        _c.StartSession(table);
        var order = table.PlaceOrder(Cafe.Lines((_c.Latte, 2), (_c.Cake, 1)), T0);
        var cake = order.Items.Single(i => i.MenuItemId == _c.Cake.Id);
        var latte = order.Items.Single(i => i.MenuItemId == _c.Latte.Id);

        order.CancelItem(_c.Staff, cake.Id, "Allergy", T0.AddMinutes(1));

        Assert.Equal(OrderStatus.Pending, order.Status);
        Assert.Equal(5.000m, order.SubTotal);
        var line = Assert.Single(table.CurrentSession!.BillableLines());
        Assert.Equal(2.500m, line.UnitPrice);
        Assert.Equal(2, line.Quantity);
        Assert.Single(order.DomainEvents.OfType<OrderItemCancelled>());

        order.CancelItem(_c.Staff, latte.Id, "Guest left", T0.AddMinutes(2));

        Assert.Equal(OrderStatus.Cancelled, order.Status);
        Assert.Equal("All items cancelled", order.CancelReason);
        Assert.Equal(0m, order.SubTotal);
    }

    [Fact]
    public void Item_cancellation_validates_item_state_and_role()
    {
        var (_, _, order) = _c.TableWithOrder();
        var item = order.Items.Single();

        Cafe.FailsWith(DomainErrors.Forbidden, () => order.CancelItem(_c.Barista, item.Id, "x", T0));
        Cafe.FailsWith(DomainErrors.Validation, () => order.CancelItem(_c.Staff, Guid.NewGuid(), "x", T0));

        order.StartPreparing(_c.Barista, T0);
        order.MarkReady(_c.Barista, T0);
        Cafe.FailsWith(DomainErrors.InvalidStateTransition, () => order.CancelItem(_c.Staff, item.Id, "x", T0)); // already made
    }

    [Fact]
    public void An_item_cannot_be_cancelled_twice()
    {
        var table = _c.NewTable();
        _c.StartSession(table);
        var order = table.PlaceOrder(Cafe.Lines((_c.Latte, 1), (_c.Cake, 1)), T0);
        var cake = order.Items.Single(i => i.MenuItemId == _c.Cake.Id);

        order.CancelItem(_c.Staff, cake.Id, "Allergy", T0);

        Cafe.FailsWith(DomainErrors.Validation, () => order.CancelItem(_c.Staff, cake.Id, "Again", T0));
    }
}
