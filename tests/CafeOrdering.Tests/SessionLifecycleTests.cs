using CafeOrdering.Domain.Common;
using CafeOrdering.Domain.Enums;
using CafeOrdering.Domain.Events;

namespace CafeOrdering.Tests;

public class SessionLifecycleTests
{
    private static readonly DateTimeOffset T0 = Cafe.T0;
    private readonly Cafe _c = new();

    /// <summary>Cash-paid table with the order fully served - ready for staff to reset.</summary>
    private (CafeOrdering.Domain.Tables.Table Table, string Token) SettledTable()
    {
        var (table, token, order) = _c.TableWithOrder();
        _c.ServeFully(order);
        table.RequestBill(_c.Pricing, T0.AddMinutes(20));
        table.ChoosePaymentMethod(PaymentMethod.Cash, T0.AddMinutes(21));
        table.ConfirmCashPayment(_c.Staff, T0.AddMinutes(22));
        return (table, token);
    }

    // ------------------------------------------------------------------ QR scan / session start

    [Fact]
    public void Scanning_an_available_table_starts_an_active_session_bound_to_it()
    {
        var table = _c.NewTable(7);

        var token = _c.StartSession(table);

        var session = table.CurrentSession!;
        Assert.Equal(TableStatus.Occupied, table.Status);
        Assert.Equal(SessionStatus.Active, session.Status);
        Assert.Equal(table.Id, session.TableId);
        Assert.Equal(token, session.SessionToken);
        Assert.True(session.AcceptsToken(token));
        Assert.False(session.AcceptsToken(token + "x"));
        Assert.False(session.AcceptsToken(null));
        Assert.False(session.AcceptsToken(""));
        Assert.Contains(Cafe.AllEvents(table), e => e is SessionStarted);
    }

    [Fact]
    public void Second_scan_of_an_occupied_table_is_refused_and_exposes_nothing()
    {
        var table = _c.NewTable();
        var token = _c.StartSession(table);

        Cafe.FailsWith(DomainErrors.TableNotAvailable, () => table.StartSession(_c.Tokens.NewSessionToken(), T0.AddMinutes(1)));

        Assert.Single(table.Sessions);
        Assert.Equal(token, table.CurrentSession!.SessionToken);
    }

    [Fact]
    public void A_table_in_billing_or_closed_state_also_refuses_new_sessions()
    {
        var (billing, _, _) = _c.TableInBilling();
        Cafe.FailsWith(DomainErrors.TableNotAvailable, () => billing.StartSession(_c.Tokens.NewSessionToken(), T0));

        var (closed, _) = SettledTable();
        Assert.Equal(TableStatus.Closed, closed.Status);
        Cafe.FailsWith(DomainErrors.TableNotAvailable, () => closed.StartSession(_c.Tokens.NewSessionToken(), T0));
    }

    [Fact]
    public void Join_pin_lets_a_companion_in_only_while_occupied_or_available()
    {
        var table = _c.NewTable();
        var pin = table.CurrentSessionSecret;
        Assert.True(table.VerifyJoinPin(pin)); // Allowed while Available (for QR scan start)

        _c.StartSession(table);

        Assert.True(table.VerifyJoinPin(pin));
        Assert.False(table.VerifyJoinPin("000000" == pin ? "111111" : "000000"));
        Assert.False(table.VerifyJoinPin(null));
        Assert.False(table.VerifyJoinPin(""));
        Assert.False(table.VerifyJoinPin(pin + "0"));
    }

    [Fact]
    public void Operations_without_a_session_fail_cleanly()
    {
        var table = _c.NewTable();

        Cafe.FailsWith(DomainErrors.NoCurrentSession, () => table.PlaceOrder(Cafe.Lines((_c.Latte, 1)), T0));
        Cafe.FailsWith(DomainErrors.NoCurrentSession, () => table.RequestBill(_c.Pricing, T0));
        Cafe.FailsWith(DomainErrors.NoCurrentSession, () => table.RequestService(ServiceRequestType.Water, null, T0));
        Cafe.FailsWith(DomainErrors.NoCurrentSession, () => table.ConfirmCashPayment(_c.Staff, T0));
        Cafe.FailsWith(DomainErrors.NoCurrentSession, () => table.CompleteAndReset(_c.Staff, "123456", T0));
    }

    [Fact]
    public void Stale_sessions_are_detectable()
    {
        var table = _c.NewTable();
        _c.StartSession(table, T0);
        var session = table.CurrentSession!;

        Assert.False(session.IsStale(T0.AddHours(5), TimeSpan.FromHours(6)));
        Assert.True(session.IsStale(T0.AddHours(7), TimeSpan.FromHours(6)));
    }

    // ------------------------------------------------------------------ complete & reset

    [Fact]
    public void Complete_and_reset_expires_the_old_session_rotates_the_secret_and_readies_the_next_guest()
    {
        var (table, oldToken) = SettledTable();
        var oldSession = table.CurrentSession!;
        var oldSecret = table.CurrentSessionSecret;
        Assert.True(oldSession.AcceptsToken(oldToken)); // the paid receipt stays viewable until staff resets

        var newPin = _c.NewPin(table);
        table.CompleteAndReset(_c.Staff, newPin, T0.AddMinutes(25));

        Assert.Equal(TableStatus.Available, table.Status);
        Assert.Equal(SessionStatus.Expired, oldSession.Status);
        Assert.Equal(SessionEndReason.Completed, oldSession.EndReason);
        Assert.Equal(_c.Staff.Id, oldSession.ResetByUserId);
        Assert.Equal(T0.AddMinutes(25), oldSession.EndedAt);
        Assert.False(oldSession.AcceptsToken(oldToken)); // old token / URL is dead
        Assert.Null(table.CurrentSession);
        Assert.Equal(newPin, table.CurrentSessionSecret);
        Assert.NotEqual(oldSecret, table.CurrentSessionSecret);
        Assert.False(table.VerifyJoinPin(oldSecret));

        // The old session can no longer reach or alter anything on the table.
        Cafe.FailsWith(DomainErrors.NoCurrentSession, () => table.PlaceOrder(Cafe.Lines((_c.Latte, 1)), T0.AddMinutes(26)));
        Cafe.FailsWith(DomainErrors.NoCurrentSession, () => table.RequestBill(_c.Pricing, T0.AddMinutes(26)));

        // Next guest gets a brand-new, independent session.
        var newToken = _c.StartSession(table, T0.AddMinutes(30));
        var newSession = table.CurrentSession!;
        Assert.NotEqual(oldSession.Id, newSession.Id);
        Assert.NotEqual(oldToken, newToken);
        Assert.False(newSession.AcceptsToken(oldToken));
        Assert.True(newSession.AcceptsToken(newToken));
        Assert.Empty(newSession.Orders);
        Assert.Null(newSession.Invoice);

        var reset = Assert.Single(Cafe.AllEvents(table).OfType<TableReset>());
        Assert.Equal(_c.Staff.Id, reset.ResetByUserId);
        Assert.Equal(oldSession.Id, reset.SessionId);
    }

    [Fact]
    public void Reset_is_refused_until_payment_is_settled()
    {
        // Occupied (ordered, not billed)
        var (occupied, _, _) = _c.TableWithOrder();
        Cafe.FailsWith(DomainErrors.PaymentNotSettled, () => occupied.CompleteAndReset(_c.Staff, _c.NewPin(occupied), T0));

        // Billing, cash chosen but not confirmed
        var (cash, _, _) = _c.TableInBilling();
        cash.ChoosePaymentMethod(PaymentMethod.Cash, T0.AddMinutes(31));
        Cafe.FailsWith(DomainErrors.PaymentNotSettled, () => cash.CompleteAndReset(_c.Staff, _c.NewPin(cash), T0));
        Assert.Equal(SessionStatus.PaymentRequested, cash.CurrentSession!.Status);

        // Billing, CliQ waiting for verification
        var (cliq, _, _) = _c.TableInBilling();
        cliq.ChoosePaymentMethod(PaymentMethod.CliQ, T0.AddMinutes(31));
        Cafe.FailsWith(DomainErrors.PaymentNotSettled, () => cliq.CompleteAndReset(_c.Staff, _c.NewPin(cliq), T0));
        Assert.Equal(TableStatus.Billing, cliq.Status);
    }

    [Fact]
    public void Only_staff_or_manager_can_reset_a_table()
    {
        var (table, _) = SettledTable();
        var pin = _c.NewPin(table);

        Cafe.FailsWith(DomainErrors.Forbidden, () => table.CompleteAndReset(_c.Barista, pin, T0));
        Assert.Equal(TableStatus.Closed, table.Status);

        var deactivated = CafeOrdering.Domain.Users.User.Create("Old staff", UserRole.Staff);
        deactivated.SetActive(_c.Manager, false, T0);
        Cafe.FailsWith(DomainErrors.Forbidden, () => table.CompleteAndReset(deactivated, pin, T0));

        table.CompleteAndReset(_c.Manager, pin, T0.AddMinutes(30));
        Assert.Equal(TableStatus.Available, table.Status);
    }

    [Fact]
    public void Reset_is_refused_while_orders_are_still_unfinished()
    {
        var (table, _, order) = _c.TableWithOrder();               // order is still Pending
        table.RequestBill(_c.Pricing, T0.AddMinutes(10));
        table.ChoosePaymentMethod(PaymentMethod.Cash, T0.AddMinutes(11));
        table.ConfirmCashPayment(_c.Staff, T0.AddMinutes(12));
        var pin = _c.NewPin(table);

        Cafe.FailsWith(DomainErrors.UnfinishedOrders, () => table.CompleteAndReset(_c.Staff, pin, T0.AddMinutes(13)));

        _c.ServeFully(order); // barista and staff finish the job even though the bill is paid
        table.CompleteAndReset(_c.Staff, pin, T0.AddMinutes(20));
        Assert.Equal(TableStatus.Available, table.Status);
    }

    [Theory]
    [InlineData("12345")]
    [InlineData("1234567")]
    [InlineData("abcdef")]
    [InlineData("")]
    public void The_new_join_pin_must_be_valid(string pin)
    {
        var (table, _) = SettledTable();
        Cafe.FailsWith(DomainErrors.Validation, () => table.CompleteAndReset(_c.Staff, pin, T0.AddMinutes(30)));
        Assert.Equal(TableStatus.Closed, table.Status);
    }

    [Fact]
    public void The_new_join_pin_must_differ_from_the_old_one()
    {
        var (table, _) = SettledTable();
        Cafe.FailsWith(DomainErrors.Validation, () => table.CompleteAndReset(_c.Staff, table.CurrentSessionSecret, T0.AddMinutes(30)));
        Assert.Equal(SessionStatus.Paid, table.CurrentSession!.Status);
    }

    [Fact]
    public void Reset_cannot_be_applied_twice()
    {
        var (table, _) = SettledTable();
        table.CompleteAndReset(_c.Staff, _c.NewPin(table), T0.AddMinutes(30));

        Cafe.FailsWith(DomainErrors.NoCurrentSession, () => table.CompleteAndReset(_c.Staff, _c.NewPin(table), T0.AddMinutes(31)));
    }

    // ------------------------------------------------------------------ abandon

    [Fact]
    public void Staff_can_abandon_a_session_nobody_ordered_in()
    {
        var table = _c.NewTable();
        _c.StartSession(table);
        var session = table.CurrentSession!;
        var pin = _c.NewPin(table);

        table.AbandonSession(_c.Staff, pin, T0.AddMinutes(5));

        Assert.Equal(TableStatus.Available, table.Status);
        Assert.Equal(SessionStatus.Expired, session.Status);
        Assert.Equal(SessionEndReason.Abandoned, session.EndReason);
        Assert.Equal(pin, table.CurrentSessionSecret);
        Assert.Contains(Cafe.AllEvents(table).OfType<TableReset>(), r => r.Reason == SessionEndReason.Abandoned);
    }

    [Fact]
    public void A_session_with_only_cancelled_orders_can_be_abandoned()
    {
        var (table, _, order) = _c.TableWithOrder();
        order.Cancel(_c.Staff, "Guest left", T0.AddMinutes(3));

        table.AbandonSession(_c.Staff, _c.NewPin(table), T0.AddMinutes(5));

        Assert.Equal(TableStatus.Available, table.Status);
    }

    [Fact]
    public void A_session_with_unpaid_orders_can_never_be_abandoned()
    {
        var (table, _, _) = _c.TableWithOrder();
        Cafe.FailsWith(DomainErrors.UnpaidOrdersExist, () => table.AbandonSession(_c.Staff, _c.NewPin(table), T0.AddMinutes(5)));
        Assert.Equal(TableStatus.Occupied, table.Status);
    }

    [Fact]
    public void Only_staff_can_abandon_and_not_while_billing()
    {
        var table = _c.NewTable();
        _c.StartSession(table);
        Cafe.FailsWith(DomainErrors.Forbidden, () => table.AbandonSession(_c.Barista, _c.NewPin(table), T0));

        var (billing, _, _) = _c.TableInBilling();
        Cafe.FailsWith(DomainErrors.InvalidStateTransition, () => billing.AbandonSession(_c.Staff, _c.NewPin(billing), T0));
    }

    // ------------------------------------------------------------------ billing

    [Fact]
    public void Requesting_a_bill_with_nothing_to_pay_is_refused()
    {
        var table = _c.NewTable();
        _c.StartSession(table);
        Cafe.FailsWith(DomainErrors.NoBillableOrders, () => table.RequestBill(_c.Pricing, T0));
        Assert.Equal(TableStatus.Occupied, table.Status);
        Assert.Equal(SessionStatus.Active, table.CurrentSession!.Status);

        var order = table.PlaceOrder(Cafe.Lines((_c.Latte, 1)), T0);
        order.Cancel(_c.Staff, "Mistake", T0);
        Cafe.FailsWith(DomainErrors.NoBillableOrders, () => table.RequestBill(_c.Pricing, T0));
    }

    [Fact]
    public void The_invoice_is_computed_server_side_from_order_snapshots()
    {
        var table = _c.NewTable();
        _c.StartSession(table);
        table.PlaceOrder(Cafe.Lines((_c.Latte, 2)), T0);
        table.PlaceOrder(Cafe.Lines((_c.Cake, 1)), T0.AddMinutes(10)); // second order, same sitting

        var invoice = table.RequestBill(_c.Pricing, T0.AddMinutes(20));

        var expected = _c.Pricing.Calculate(table.CurrentSession!.BillableLines());
        Assert.Equal(8.250m, invoice.SubTotal);
        Assert.Equal(expected.TotalAmount, invoice.TotalAmount);
        Assert.Equal(10.527m, invoice.TotalAmount);
        Assert.Equal(invoice.ServiceFeeAmount + invoice.TaxAmount, invoice.TaxOrService);
        Assert.Equal(PaymentStatus.Unpaid, invoice.PaymentStatus);
        Assert.Null(invoice.PaymentMethod);
        Assert.Equal(TableStatus.Billing, table.Status);
        Assert.Equal(SessionStatus.PaymentRequested, table.CurrentSession!.Status);
    }

    [Fact]
    public void Requesting_the_bill_twice_returns_the_same_invoice()
    {
        var (table, _, _) = _c.TableInBilling();
        var first = table.CurrentSession!.Invoice!;

        var second = table.RequestBill(_c.Pricing, T0.AddMinutes(40));

        Assert.Same(first, second);
        Assert.Single(Cafe.AllEvents(table).OfType<BillRequested>());
    }

    [Fact]
    public void Ordering_is_blocked_while_the_bill_is_requested()
    {
        var (table, _, _) = _c.TableInBilling();
        Cafe.FailsWith(DomainErrors.SessionNotActive, () => table.PlaceOrder(Cafe.Lines((_c.Cake, 1)), T0.AddMinutes(40)));
    }

    [Fact]
    public void Customer_can_reopen_ordering_add_dessert_and_get_one_combined_invoice()
    {
        var (table, _, _) = _c.TableInBilling();
        var invoice = table.CurrentSession!.Invoice!;
        Assert.Equal(5.000m, invoice.SubTotal);

        table.ReopenOrdering(T0.AddMinutes(35));
        Assert.Equal(TableStatus.Occupied, table.Status);
        Assert.Equal(SessionStatus.Active, table.CurrentSession!.Status);

        table.PlaceOrder(Cafe.Lines((_c.Cake, 1)), T0.AddMinutes(36));
        var again = table.RequestBill(_c.Pricing, T0.AddMinutes(45));

        Assert.Same(invoice, again);                 // one invoice per session
        Assert.Equal(8.250m, again.SubTotal);
        Assert.Equal(10.527m, again.TotalAmount);
        Assert.Equal(TableStatus.Billing, table.Status);
        Assert.Contains(Cafe.AllEvents(table), e => e is BillReopened);
    }

    [Fact]
    public void Ordering_cannot_be_reopened_while_a_cliq_transfer_awaits_verification()
    {
        var (table, _, _) = _c.TableInBilling();
        table.ChoosePaymentMethod(PaymentMethod.CliQ, T0.AddMinutes(31));

        Cafe.FailsWith(DomainErrors.PaymentInProgress, () => table.ReopenOrdering(T0.AddMinutes(32)));

        table.RejectCliQPayment(_c.Staff, "Transfer not found", T0.AddMinutes(33));
        table.ReopenOrdering(T0.AddMinutes(34)); // allowed again after rejection
        Assert.Equal(SessionStatus.Active, table.CurrentSession!.Status);
        Assert.Null(table.CurrentSession.Invoice!.PaymentMethod);
        Assert.Equal(PaymentStatus.Unpaid, table.CurrentSession.Invoice.PaymentStatus);
    }

    [Fact]
    public void Ordering_cannot_be_reopened_after_payment()
    {
        var (table, _) = SettledTable();
        Assert.Throws<InvalidStateTransitionException>(() => table.ReopenOrdering(T0.AddMinutes(40)));
    }

    [Fact]
    public void Every_state_change_is_visible_as_an_event_for_the_real_time_layer()
    {
        var (table, _) = SettledTable();
        table.CompleteAndReset(_c.Staff, _c.NewPin(table), T0.AddMinutes(30));

        var statuses = Cafe.AllEvents(table).OfType<TableStatusChanged>().Select(e => e.To).ToList();

        Assert.Equal(
            new[] { TableStatus.Occupied, TableStatus.Billing, TableStatus.Closed, TableStatus.Available },
            statuses);
    }
}
