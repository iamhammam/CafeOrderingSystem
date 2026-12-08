using CafeOrdering.Domain.Billing;

namespace CafeOrdering.Application.Pricing;

/// <summary>
/// Single source of truth for invoice maths. Input = database snapshots only (unit price x quantity),
/// output = validated <see cref="InvoiceTotals"/>. Rounding: each fee component is rounded once,
/// half away from zero, to the currency's decimals; the total is the exact sum of the rounded parts.
/// </summary>
public sealed class PricingEngine : IPricingCalculator
{
    private readonly PricingOptions _options;

    public PricingEngine(PricingOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.Validate();
        _options = options;
    }

    public InvoiceTotals Calculate(IReadOnlyCollection<PricedLine> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);

        decimal subTotal = 0m;
        foreach (var line in lines)
        {
            if (line.Quantity <= 0) throw new ArgumentOutOfRangeException(nameof(lines), "Quantity must be positive.");
            if (line.UnitPrice < 0) throw new ArgumentOutOfRangeException(nameof(lines), "Unit price cannot be negative.");
            subTotal += line.UnitPrice * line.Quantity;
        }

        subTotal = Round(subTotal);
        var serviceFee = Round(subTotal * _options.ServiceFeeRate);
        var taxBase = _options.ApplyTaxOnServiceFee ? subTotal + serviceFee : subTotal;
        var tax = Round(taxBase * _options.TaxRate);

        return new InvoiceTotals(subTotal, serviceFee, tax, subTotal + serviceFee + tax, _options.Currency);
    }

    private decimal Round(decimal value) =>
        decimal.Round(value, _options.Decimals, MidpointRounding.AwayFromZero);
}
