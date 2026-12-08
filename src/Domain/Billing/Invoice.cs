using CafeOrdering.Domain.Authorization;
using CafeOrdering.Domain.Common;
using CafeOrdering.Domain.Enums;
using CafeOrdering.Domain.Events;
using CafeOrdering.Domain.Users;
using Method = CafeOrdering.Domain.Enums.PaymentMethod;

namespace CafeOrdering.Domain.Billing;

/// <summary>
/// One invoice per session. Amounts are always computed on the server from order-item snapshots.
/// All mutating members are <c>internal</c>: they are reachable only through the <c>Table</c> aggregate,
/// which keeps the table / session / invoice states consistent.
/// </summary>
public sealed class Invoice : Entity
{
    private Invoice() { }

    public Guid SessionId { get; private set; }
    public Guid TableId { get; private set; }
    public decimal SubTotal { get; private set; }
    public decimal ServiceFeeAmount { get; private set; }
    public decimal TaxAmount { get; private set; }
    public decimal TotalAmount { get; private set; }
    public decimal TaxOrService => ServiceFeeAmount + TaxAmount;
    public string Currency { get; private set; } = string.Empty;
    public PaymentMethod? PaymentMethod { get; private set; }
    public PaymentStatus PaymentStatus { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? PaidAt { get; private set; }
    /// <summary>The cashier/staff who confirmed Cash/CliQ. Null for gateway-settled Visa payments.</summary>
    public Guid? ConfirmedByUserId { get; private set; }
    /// <summary>Visa: gateway payment/intent reference. CliQ: transfer reference entered by the cashier.</summary>
    public string? PaymentReference { get; private set; }
    public string? LastGatewayEventId { get; private set; }
    public string? FailureReason { get; private set; }

    internal static Invoice Create(Guid sessionId, Guid tableId, InvoiceTotals totals, DateTimeOffset now)
    {
        var invoice = new Invoice
        {
            Id = Guid.NewGuid(),
            SessionId = sessionId,
            TableId = tableId,
            PaymentStatus = PaymentStatus.Unpaid,
            CreatedAt = now
        };
        invoice.ApplyTotals(totals);
        return invoice;
    }

    internal void Recalculate(InvoiceTotals totals)
    {
        if (PaymentStatus != PaymentStatus.Unpaid || PaymentMethod is not null)
            throw new DomainException(DomainErrors.PaymentNotChangeable, "The invoice can only be recalculated while no payment has been started.");
        ApplyTotals(totals);
    }

    private void ApplyTotals(InvoiceTotals totals)
    {
        SubTotal = totals.SubTotal;
        ServiceFeeAmount = totals.ServiceFeeAmount;
        TaxAmount = totals.TaxAmount;
        TotalAmount = totals.TotalAmount;
        Currency = totals.Currency;
    }

    // ---------------------------------------------------------------- choosing / changing method

    internal void ChooseMethod(PaymentMethod method, DateTimeOffset now)
    {
        if (!Enum.IsDefined(method)) throw Guard.Invalid("Unknown payment method.");
        if (PaymentStatus != PaymentStatus.Unpaid && PaymentStatus != PaymentStatus.Failed)
            throw new DomainException(DomainErrors.PaymentNotChangeable, "The payment method can no longer be changed.");
        if (PaymentMethod == Method.Visa && PaymentReference is not null && PaymentStatus == PaymentStatus.Unpaid)
            throw new DomainException(DomainErrors.PaymentInProgress, "A card payment attempt is in progress. Cancel it first.");

        if (PaymentStatus == PaymentStatus.Failed) Move(PaymentStatus.Unpaid, null, "Retry after failure", now);

        PaymentMethod = method;
        PaymentReference = null;
        FailureReason = null;
        Raise(new PaymentMethodChosen(TableId, SessionId, Id, method, TotalAmount, now));

        // CliQ: the invoice waits for staff verification of the transfer.
        if (method == Method.CliQ) Move(PaymentStatus.PendingVerification, null, "Customer selected CliQ", now);
    }

    internal void AttachGatewayReference(string reference)
    {
        if (PaymentMethod != Method.Visa || PaymentStatus != PaymentStatus.Unpaid)
            throw new DomainException(DomainErrors.PaymentMethodMismatch, "A gateway reference can only be attached to an unpaid Visa invoice.");
        PaymentReference = Guard.NotBlank(reference, "Payment reference", 100);
    }

    internal void ClearGatewayAttempt()
    {
        if (PaymentMethod != Method.Visa || PaymentStatus != PaymentStatus.Unpaid)
            throw new DomainException(DomainErrors.PaymentMethodMismatch, "There is no card payment attempt to cancel.");
        PaymentReference = null;
    }

    // ---------------------------------------------------------------- re-open ordering

    internal void EnsureReopenable()
    {
        if (PaymentStatus != PaymentStatus.Unpaid && PaymentStatus != PaymentStatus.Failed)
            throw new DomainException(DomainErrors.PaymentInProgress, "Payment is already in progress or settled; ordering cannot be re-opened.");
        if (PaymentMethod == Method.Visa && PaymentReference is not null && PaymentStatus == PaymentStatus.Unpaid)
            throw new DomainException(DomainErrors.PaymentInProgress, "A card payment attempt is in progress. Cancel it first.");
    }

    internal void ResetForReopen(DateTimeOffset now)
    {
        EnsureReopenable();
        if (PaymentStatus == PaymentStatus.Failed) Move(PaymentStatus.Unpaid, null, "Ordering re-opened", now);
        PaymentMethod = null;
        PaymentReference = null;
        FailureReason = null;
    }

    // ---------------------------------------------------------------- settlement

    internal void ConfirmCash(User actor, DateTimeOffset now)
    {
        actor.EnsureCan(Permission.ConfirmPayments);
        if (PaymentMethod != Method.Cash)
            throw new DomainException(DomainErrors.PaymentMethodMismatch, "This invoice is not a cash invoice.");
        Settle(actor.Id, "Cash received", now);
    }

    internal void ConfirmCliQ(User actor, string? reference, DateTimeOffset now)
    {
        actor.EnsureCan(Permission.ConfirmPayments);
        if (PaymentMethod != Method.CliQ)
            throw new DomainException(DomainErrors.PaymentMethodMismatch, "This invoice is not a CliQ invoice.");
        PaymentReference = Guard.OptionalText(reference, "CliQ reference", 64);
        Settle(actor.Id, "CliQ transfer verified", now);
    }

    internal void RejectCliQ(User actor, string reason, DateTimeOffset now)
    {
        actor.EnsureCan(Permission.ConfirmPayments);
        if (PaymentMethod != Method.CliQ)
            throw new DomainException(DomainErrors.PaymentMethodMismatch, "This invoice is not a CliQ invoice.");
        var clean = Guard.NotBlank(reason, "Reason", 200);
        Move(PaymentStatus.Failed, actor.Id, clean, now);
        FailureReason = clean;
    }

    /// <summary>
    /// Applies a verified gateway callback. Idempotent: replays of the same event (or any event after the invoice
    /// is paid) are reported as <see cref="GatewayApplyResult.Duplicate"/> and change nothing.
    /// The Infrastructure layer additionally stores processed event ids (unique index) as the primary idempotency guard.
    /// </summary>
    internal GatewayApplyResult ApplyGatewayResult(GatewayPaymentResult result, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(result);
        var eventId = Guard.NotBlank(result.EventId, "Gateway event id", 100);
        var reference = Guard.NotBlank(result.Reference, "Gateway reference", 100);

        if (PaymentStatus == PaymentStatus.Paid) return GatewayApplyResult.Duplicate;
        if (LastGatewayEventId == eventId) return GatewayApplyResult.Duplicate;

        if (PaymentMethod != Method.Visa)
            throw new DomainException(DomainErrors.PaymentMethodMismatch, "This invoice is not a Visa invoice.");
        if (PaymentReference is not null && !string.Equals(PaymentReference, reference, StringComparison.Ordinal))
            throw new DomainException(DomainErrors.PaymentReferenceMismatch, "Gateway reference does not match this invoice.");

        if (!result.Succeeded)
        {
            var reason = Guard.OptionalText(result.FailureReason, "Failure reason", 200) ?? "Card payment failed";
            Move(PaymentStatus.Failed, null, reason, now);
            FailureReason = reason;
            PaymentReference ??= reference;
            LastGatewayEventId = eventId;
            return GatewayApplyResult.Applied;
        }

        // Never trust the callback blindly: amount and currency must match what the server billed.
        if (result.Amount != TotalAmount || !string.Equals(result.Currency, Currency, StringComparison.OrdinalIgnoreCase))
            throw new DomainException(DomainErrors.PaymentAmountMismatch,
                $"Gateway amount {result.Amount} {result.Currency} does not match invoice {TotalAmount} {Currency}.");

        PaymentReference ??= reference;
        LastGatewayEventId = eventId;
        Settle(null, "Visa payment confirmed by gateway", now);
        return GatewayApplyResult.Applied;
    }

    private void Settle(Guid? confirmedBy, string detail, DateTimeOffset now)
    {
        Move(PaymentStatus.Paid, confirmedBy, detail, now);
        PaidAt = now;
        ConfirmedByUserId = confirmedBy;
    }

    private void Move(PaymentStatus next, Guid? actorId, string? detail, DateTimeOffset now)
    {
        Lifecycles.Payment.EnsureCanTransition(PaymentStatus, next);
        var from = PaymentStatus;
        PaymentStatus = next;
        Raise(new PaymentStatusChanged(TableId, SessionId, Id, PaymentMethod, from, next, TotalAmount, actorId, detail, now));
    }
}
