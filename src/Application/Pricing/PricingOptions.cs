namespace CafeOrdering.Application.Pricing;

/// <summary>
/// Configurable from appsettings / environment (section "Pricing"). Defaults reflect a typical Jordanian cafe
/// (16% sales tax, 10% service charge, JOD with 3 decimals) - confirm the real rates with your accountant.
/// </summary>
public sealed class PricingOptions
{
    public decimal TaxRate { get; init; } = 0.16m;
    public decimal ServiceFeeRate { get; init; } = 0.10m;
    /// <summary>When true, tax is charged on (subtotal + service fee); otherwise on the subtotal only.</summary>
    public bool ApplyTaxOnServiceFee { get; init; } = true;
    public string Currency { get; init; } = "JOD";
    public int Decimals { get; init; } = 3;

    public void Validate()
    {
        if (TaxRate < 0 || TaxRate >= 1) throw new ArgumentOutOfRangeException(nameof(TaxRate), "TaxRate must be in [0, 1).");
        if (ServiceFeeRate < 0 || ServiceFeeRate >= 1) throw new ArgumentOutOfRangeException(nameof(ServiceFeeRate), "ServiceFeeRate must be in [0, 1).");
        if (Decimals < 0 || Decimals > 4) throw new ArgumentOutOfRangeException(nameof(Decimals), "Decimals must be between 0 and 4.");
        if (string.IsNullOrWhiteSpace(Currency) || Currency.Trim().Length != 3)
            throw new ArgumentException("Currency must be a 3-letter ISO code.", nameof(Currency));
    }
}
