using CafeOrdering.Domain.Common;

namespace CafeOrdering.Domain.Billing;

/// <summary>A billable line taken from the database snapshot of an order item (never from the client).</summary>
public readonly record struct PricedLine(decimal UnitPrice, int Quantity);

/// <summary>Domain port. The implementation (PricingEngine) lives in the Application layer.</summary>
public interface IPricingCalculator
{
    InvoiceTotals Calculate(IReadOnlyCollection<PricedLine> lines);
}

/// <summary>Validated, internally consistent invoice amounts.</summary>
public sealed class InvoiceTotals
{
    public InvoiceTotals(decimal subTotal, decimal serviceFeeAmount, decimal taxAmount, decimal totalAmount, string currency)
    {
        if (subTotal < 0 || serviceFeeAmount < 0 || taxAmount < 0 || totalAmount < 0)
            throw Guard.Invalid("Invoice amounts cannot be negative.");
        if (totalAmount != subTotal + serviceFeeAmount + taxAmount)
            throw Guard.Invalid("Invoice total must equal subtotal + service fee + tax.");

        SubTotal = subTotal;
        ServiceFeeAmount = serviceFeeAmount;
        TaxAmount = taxAmount;
        TotalAmount = totalAmount;
        Currency = Guard.NotBlank(currency, "Currency", 3).ToUpperInvariant();
    }

    public decimal SubTotal { get; }
    public decimal ServiceFeeAmount { get; }
    public decimal TaxAmount { get; }
    public decimal TotalAmount { get; }
    public string Currency { get; }
}

/// <summary>Normalised payment-gateway callback (already signature-verified by the Infrastructure layer).</summary>
public sealed record GatewayPaymentResult(
    string EventId,
    string Reference,
    decimal Amount,
    string Currency,
    bool Succeeded,
    string? FailureReason = null);
