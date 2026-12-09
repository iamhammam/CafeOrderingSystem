using CafeOrdering.Domain.Billing;
using CafeOrdering.Domain.Common;
using CafeOrdering.Domain.Enums;
using CafeOrdering.Domain.Events;
using CafeOrdering.Domain.Tables;

namespace CafeOrdering.Tests;

public class PaymentSettlementTests
{
    private static readonly DateTimeOffset T0 = Cafe.T0;
    private readonly Cafe _c = new();

    private static GatewayPaymentResult Success(Invoice invoice, string eventId = "evt_1", string reference = "pay_1") =>
        new(eventId, reference, invoice.TotalAmount, invoice.Currency, true);

    private (Table Table, Invoice Invoice) BillingWith(PaymentMethod method)
    {
        var (table, _, _) = _c.TableInBilling();
        table.ChoosePaymentMethod(method, T0.AddMinutes(31));
        return (table, table.CurrentSession!.Invoice!);
    }

    // ------------------------------------------------------------------ cash

    [Fact]
    public void Choosing_cash_settles_nothing_a_customer_cannot_close_the_table()
    {
        var (table, invoice) = BillingWith(PaymentMethod.Cash);

        Assert.Equal(PaymentMethod.Cash, invoice.PaymentMethod);
        Assert.Equal(PaymentStatus.Unpaid, invoice.PaymentStatus);
        Assert.Equal(SessionStatus.PaymentRequested, table.CurrentSession!.Status);
        Assert.Equal(TableStatus.Billing, table.Status);
        Cafe.FailsWith(DomainErrors.PaymentNotSettled, () => table.CompleteAndReset(_c.Staff, _c.NewPin(table), T0.AddMinutes(32)));
    }

    [Fact]
    public void Staff_confirming_cash_marks_paid_and_closes_the_table_awaiting_reset()
    {
        var (table, invoice) = BillingWith(PaymentMethod.Cash);

        table.ConfirmCashPayment(_c.Staff, T0.AddMinutes(33));

        Assert.Equal(PaymentStatus.Paid, invoice.PaymentStatus);
        Assert.Equal(_c.Staff.Id, invoice.ConfirmedByUserId);
        Assert.Equal(T0.AddMinutes(33), invoice.PaidAt);
        Assert.Equal(SessionStatus.Paid, table.CurrentSession!.Status);
        Assert.Equal(TableStatus.Closed, table.Status);
    }

    [Fact]
    public void Baristas_cannot_confirm_payments()
    {
        var (table, invoice) = BillingWith(PaymentMethod.Cash);

        Cafe.FailsWith(DomainErrors.Forbidden, () => table.ConfirmCashPayment(_c.Barista, T0.AddMinutes(33)));

        Assert.Equal(PaymentStatus.Unpaid, invoice.PaymentStatus);
        Assert.Equal(TableStatus.Billing, table.Status);
    }

    [Fact]
    public void Cash_cannot_be_confirmed_before_billing_or_for_the_wrong_method()
    {
        var (occupied, _, _) = _c.TableWithOrder();
        Cafe.FailsWith(DomainErrors.SessionNotInBilling, () => occupied.ConfirmCashPayment(_c.Staff, T0));

        var (noMethod, _, _) = _c.TableInBilling(); // bill requested, method not chosen yet
        Cafe.FailsWith(DomainErrors.PaymentMethodMismatch, () => noMethod.ConfirmCashPayment(_c.Staff, T0));

        var (cliq, _) = BillingWith(PaymentMethod.CliQ);
        Cafe.FailsWith(DomainErrors.PaymentMethodMismatch, () => cliq.ConfirmCashPayment(_c.Staff, T0));
    }

    [Fact]
    public void A_paid_invoice_can_not_be_paid_or_changed_again()
    {
        var (table, _) = BillingWith(PaymentMethod.Cash);
        table.ConfirmCashPayment(_c.Staff, T0.AddMinutes(33));

        Assert.Throws<InvalidStateTransitionException>(() => table.ConfirmCashPayment(_c.Staff, T0.AddMinutes(34)));
        Cafe.FailsWith(DomainErrors.SessionNotInBilling, () => table.ChoosePaymentMethod(PaymentMethod.Visa, T0.AddMinutes(35)));
    }

    [Fact]
    public void Customer_can_switch_between_cash_and_visa_before_anything_is_in_progress()
    {
        var (table, invoice) = BillingWith(PaymentMethod.Cash);

        table.ChoosePaymentMethod(PaymentMethod.Visa, T0.AddMinutes(32));

        Assert.Equal(PaymentMethod.Visa, invoice.PaymentMethod);
        Assert.Equal(PaymentStatus.Unpaid, invoice.PaymentStatus);
    }

    // ------------------------------------------------------------------ CliQ

    [Fact]
    public void Cliq_waits_for_staff_verification_before_anything_closes()
    {
        var (table, invoice) = BillingWith(PaymentMethod.CliQ);

        Assert.Equal(PaymentStatus.PendingVerification, invoice.PaymentStatus);
        Assert.Equal(TableStatus.Billing, table.Status);
        Cafe.FailsWith(DomainErrors.PaymentNotSettled, () => table.CompleteAndReset(_c.Staff, _c.NewPin(table), T0));
        Cafe.FailsWith(DomainErrors.PaymentNotChangeable, () => table.ChoosePaymentMethod(PaymentMethod.Cash, T0.AddMinutes(32)));
    }

    [Fact]
    public void Staff_verifying_cliq_settles_the_invoice_and_records_the_reference()
    {
        var (table, invoice) = BillingWith(PaymentMethod.CliQ);

        table.ConfirmCliQPayment(_c.Staff, "CLQ-2026-0042", T0.AddMinutes(33));

        Assert.Equal(PaymentStatus.Paid, invoice.PaymentStatus);
        Assert.Equal("CLQ-2026-0042", invoice.PaymentReference);
        Assert.Equal(_c.Staff.Id, invoice.ConfirmedByUserId);
        Assert.Equal(TableStatus.Closed, table.Status);
    }

    [Fact]
    public void Cliq_confirmation_is_restricted_and_validated()
    {
        var (table, invoice) = BillingWith(PaymentMethod.CliQ);

        Cafe.FailsWith(DomainErrors.Forbidden, () => table.ConfirmCliQPayment(_c.Barista, null, T0));
        Cafe.FailsWith(DomainErrors.Validation, () => table.ConfirmCliQPayment(_c.Staff, new string('9', 65), T0));
        Assert.Equal(PaymentStatus.PendingVerification, invoice.PaymentStatus);
    }

    [Fact]
    public void Rejected_cliq_keeps_the_table_billing_and_lets_the_guest_pick_another_method()
    {
        var (table, invoice) = BillingWith(PaymentMethod.CliQ);

        Cafe.FailsWith(DomainErrors.Validation, () => table.RejectCliQPayment(_c.Staff, " ", T0));
        table.RejectCliQPayment(_c.Staff, "Transfer not received", T0.AddMinutes(33));

        Assert.Equal(PaymentStatus.Failed, invoice.PaymentStatus);
        Assert.Equal("Transfer not received", invoice.FailureReason);
        Assert.Equal(TableStatus.Billing, table.Status);

        table.ChoosePaymentMethod(PaymentMethod.Cash, T0.AddMinutes(34));
        Assert.Equal(PaymentStatus.Unpaid, invoice.PaymentStatus);
        Assert.Equal(PaymentMethod.Cash, invoice.PaymentMethod);
        table.ConfirmCashPayment(_c.Staff, T0.AddMinutes(35));
        Assert.Equal(TableStatus.Closed, table.Status);
    }

    // ------------------------------------------------------------------ Visa (gateway callback)

    [Fact]
    public void Verified_gateway_success_marks_paid_without_staff_and_flags_the_table_as_paid_by_visa()
    {
        var (table, invoice) = BillingWith(PaymentMethod.Visa);

        var result = table.ApplyVisaGatewayResult(Success(invoice), T0.AddMinutes(33));

        Assert.Equal(GatewayApplyResult.Applied, result);
        Assert.Equal(PaymentStatus.Paid, invoice.PaymentStatus);
        Assert.Null(invoice.ConfirmedByUserId);
        Assert.Equal("pay_1", invoice.PaymentReference);
        Assert.Equal(TableStatus.Closed, table.Status);
        Assert.Equal(SessionStatus.Paid, table.CurrentSession!.Status);

        var paid = Cafe.AllEvents(table).OfType<PaymentStatusChanged>().Single(e => e.To == PaymentStatus.Paid);
        Assert.Equal(PaymentMethod.Visa, paid.Method);   // drives "Table 1 paid via Visa" on the staff screen
        Assert.Equal(table.Id, paid.TableId);
        Assert.Null(paid.ActorId);
        Assert.Equal(invoice.TotalAmount, paid.TotalAmount);
    }

    [Fact]
    public void Replayed_gateway_callbacks_are_idempotent()
    {
        var (table, invoice) = BillingWith(PaymentMethod.Visa);
        table.ApplyVisaGatewayResult(Success(invoice), T0.AddMinutes(33));
        var paidAt = invoice.PaidAt;

        var sameEvent = table.ApplyVisaGatewayResult(Success(invoice), T0.AddMinutes(50));
        var otherEvent = table.ApplyVisaGatewayResult(Success(invoice, "evt_2", "pay_1"), T0.AddMinutes(51));

        Assert.Equal(GatewayApplyResult.Duplicate, sameEvent);
        Assert.Equal(GatewayApplyResult.Duplicate, otherEvent);
        Assert.Equal(paidAt, invoice.PaidAt);
        Assert.Single(Cafe.AllEvents(table).OfType<PaymentStatusChanged>(), e => e.To == PaymentStatus.Paid);
    }

    [Fact]
    public void A_callback_with_the_wrong_amount_or_currency_never_settles_the_invoice()
    {
        var (table, invoice) = BillingWith(PaymentMethod.Visa);

        var cheaper = new GatewayPaymentResult("evt_1", "pay_1", invoice.TotalAmount - 0.001m, invoice.Currency, true);
        var wrongCurrency = new GatewayPaymentResult("evt_2", "pay_1", invoice.TotalAmount, "USD", true);

        Cafe.FailsWith(DomainErrors.PaymentAmountMismatch, () => table.ApplyVisaGatewayResult(cheaper, T0.AddMinutes(33)));
        Cafe.FailsWith(DomainErrors.PaymentAmountMismatch, () => table.ApplyVisaGatewayResult(wrongCurrency, T0.AddMinutes(33)));

        Assert.Equal(PaymentStatus.Unpaid, invoice.PaymentStatus);
        Assert.Equal(TableStatus.Billing, table.Status);
        Assert.Null(invoice.LastGatewayEventId); // a rejected callback is not remembered as processed
    }

    [Fact]
    public void A_failed_card_payment_can_be_retried()
    {
        var (table, invoice) = BillingWith(PaymentMethod.Visa);

        var failed = new GatewayPaymentResult("evt_1", "pay_1", invoice.TotalAmount, invoice.Currency, false, "Card declined");
        Assert.Equal(GatewayApplyResult.Applied, table.ApplyVisaGatewayResult(failed, T0.AddMinutes(33)));

        Assert.Equal(PaymentStatus.Failed, invoice.PaymentStatus);
        Assert.Equal("Card declined", invoice.FailureReason);
        Assert.Equal(TableStatus.Billing, table.Status);

        table.ChoosePaymentMethod(PaymentMethod.Visa, T0.AddMinutes(34));
        Assert.Equal(PaymentStatus.Unpaid, invoice.PaymentStatus);

        table.ApplyVisaGatewayResult(Success(invoice, "evt_2", "pay_2"), T0.AddMinutes(35));
        Assert.Equal(PaymentStatus.Paid, invoice.PaymentStatus);
        Assert.Equal("pay_2", invoice.PaymentReference);
    }

    [Fact]
    public void Gateway_callbacks_are_refused_for_other_methods_missing_invoices_and_wrong_references()
    {
        var (cash, cashInvoice) = BillingWith(PaymentMethod.Cash);
        Cafe.FailsWith(DomainErrors.PaymentMethodMismatch, () => cash.ApplyVisaGatewayResult(Success(cashInvoice), T0));

        var (occupied, _, _) = _c.TableWithOrder();
        var anyResult = new GatewayPaymentResult("evt_9", "pay_9", 1m, "JOD", true);
        Cafe.FailsWith(DomainErrors.SessionNotInBilling, () => occupied.ApplyVisaGatewayResult(anyResult, T0));

        var (visa, visaInvoice) = BillingWith(PaymentMethod.Visa);
        visa.AttachGatewayReference("pay_A");
        Cafe.FailsWith(DomainErrors.PaymentReferenceMismatch, () => visa.ApplyVisaGatewayResult(Success(visaInvoice, "evt_1", "pay_B"), T0));
        Assert.Equal(PaymentStatus.Unpaid, visaInvoice.PaymentStatus);

        Cafe.FailsWith(DomainErrors.Validation, () => visa.ApplyVisaGatewayResult(Success(visaInvoice, " ", "pay_A"), T0));
    }

    [Fact]
    public void Ordering_cannot_be_reopened_during_a_card_attempt_until_staff_cancels_it()
    {
        var (table, invoice) = BillingWith(PaymentMethod.Visa);
        table.AttachGatewayReference("pay_A");

        Cafe.FailsWith(DomainErrors.PaymentInProgress, () => table.ReopenOrdering(T0.AddMinutes(34)));
        Cafe.FailsWith(DomainErrors.PaymentInProgress, () => table.ChoosePaymentMethod(PaymentMethod.Cash, T0.AddMinutes(34)));
        Cafe.FailsWith(DomainErrors.Forbidden, () => table.CancelVisaAttempt(_c.Barista));

        table.CancelVisaAttempt(_c.Staff);
        table.ReopenOrdering(T0.AddMinutes(35));

        Assert.Equal(SessionStatus.Active, table.CurrentSession!.Status);
        Assert.Null(invoice.PaymentReference);
    }

    // ------------------------------------------------------------------ audit-relevant events

    [Fact]
    public void Settlement_events_identify_who_confirmed_the_payment()
    {
        var (table, _) = BillingWith(PaymentMethod.Cash);
        table.ConfirmCashPayment(_c.Staff, T0.AddMinutes(33));

        var paid = Cafe.AllEvents(table).OfType<PaymentStatusChanged>().Single(e => e.To == PaymentStatus.Paid);

        Assert.Equal(_c.Staff.Id, paid.ActorId);
        Assert.Equal(PaymentMethod.Cash, paid.Method);
    }
}
