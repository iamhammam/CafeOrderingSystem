using CafeOrdering.Application.Pricing;
using CafeOrdering.Domain.Billing;

namespace CafeOrdering.Tests;

public class PricingEngineTests
{
    private static PricedLine L(decimal price, int qty) => new(price, qty);

    [Fact]
    public void Calculates_subtotal_service_fee_tax_and_total()
    {
        var engine = new PricingEngine(new PricingOptions()); // 10% service, 16% tax on (sub + service)

        var t = engine.Calculate(new[] { L(2.500m, 2), L(3.250m, 1) });

        Assert.Equal(8.250m, t.SubTotal);
        Assert.Equal(0.825m, t.ServiceFeeAmount);
        Assert.Equal(1.452m, t.TaxAmount);      // (8.250 + 0.825) * 0.16
        Assert.Equal(10.527m, t.TotalAmount);
        Assert.Equal("JOD", t.Currency);
    }

    [Fact]
    public void Tax_can_be_charged_on_subtotal_only()
    {
        var engine = new PricingEngine(new PricingOptions { ApplyTaxOnServiceFee = false });

        var t = engine.Calculate(new[] { L(10.000m, 1) });

        Assert.Equal(10.000m, t.SubTotal);
        Assert.Equal(1.000m, t.ServiceFeeAmount);
        Assert.Equal(1.600m, t.TaxAmount);
        Assert.Equal(12.600m, t.TotalAmount);
    }

    [Fact]
    public void Rounds_half_away_from_zero_not_bankers()
    {
        var engine = new PricingEngine(new PricingOptions());

        var t = engine.Calculate(new[] { L(0.005m, 1) });

        Assert.Equal(0.005m, t.SubTotal);
        Assert.Equal(0.001m, t.ServiceFeeAmount); // 0.0005 -> 0.001 (banker's rounding would give 0.000)
        Assert.Equal(0.001m, t.TaxAmount);        // 0.006 * 0.16 = 0.00096 -> 0.001
        Assert.Equal(0.007m, t.TotalAmount);
    }

    [Fact]
    public void Rounds_each_component_once_to_three_decimals()
    {
        var engine = new PricingEngine(new PricingOptions());

        var t = engine.Calculate(new[] { L(0.333m, 1) });

        Assert.Equal(0.333m, t.SubTotal);
        Assert.Equal(0.033m, t.ServiceFeeAmount); // 0.0333
        Assert.Equal(0.059m, t.TaxAmount);        // 0.366 * 0.16 = 0.05856
        Assert.Equal(0.425m, t.TotalAmount);
    }

    [Fact]
    public void Zero_rates_mean_total_equals_subtotal()
    {
        var engine = new PricingEngine(new PricingOptions { TaxRate = 0m, ServiceFeeRate = 0m });

        var t = engine.Calculate(new[] { L(4.000m, 3) });

        Assert.Equal(12.000m, t.SubTotal);
        Assert.Equal(0m, t.ServiceFeeAmount);
        Assert.Equal(0m, t.TaxAmount);
        Assert.Equal(12.000m, t.TotalAmount);
    }

    [Fact]
    public void Empty_basket_gives_zero_totals()
    {
        var t = new PricingEngine(new PricingOptions()).Calculate(Array.Empty<PricedLine>());
        Assert.Equal(0m, t.TotalAmount);
    }

    [Theory]
    [InlineData(1.000, 1)]
    [InlineData(2.750, 3)]
    [InlineData(0.001, 20)]
    [InlineData(999.999, 20)]
    [InlineData(4.125, 7)]
    public void Total_is_always_the_exact_sum_of_its_rounded_parts(double price, int qty)
    {
        var t = new PricingEngine(new PricingOptions()).Calculate(new[] { L((decimal)price, qty) });

        Assert.Equal(t.SubTotal + t.ServiceFeeAmount + t.TaxAmount, t.TotalAmount);
        Assert.Equal(decimal.Round(t.TotalAmount, 3), t.TotalAmount);
    }

    [Fact]
    public void Same_input_always_gives_same_output()
    {
        var engine = new PricingEngine(new PricingOptions());
        var lines = new[] { L(2.500m, 2), L(3.250m, 1) };
        Assert.Equal(engine.Calculate(lines).TotalAmount, engine.Calculate(lines).TotalAmount);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Rejects_non_positive_quantity(int qty)
    {
        var engine = new PricingEngine(new PricingOptions());
        Assert.Throws<ArgumentOutOfRangeException>(() => engine.Calculate(new[] { L(1m, qty) }));
    }

    [Fact]
    public void Rejects_negative_price()
    {
        var engine = new PricingEngine(new PricingOptions());
        Assert.Throws<ArgumentOutOfRangeException>(() => engine.Calculate(new[] { L(-1m, 1) }));
    }

    [Fact]
    public void Rejects_invalid_options()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new PricingEngine(new PricingOptions { TaxRate = -0.01m }));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PricingEngine(new PricingOptions { TaxRate = 1m }));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PricingEngine(new PricingOptions { ServiceFeeRate = 1.5m }));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PricingEngine(new PricingOptions { Decimals = 5 }));
        Assert.Throws<ArgumentException>(() => new PricingEngine(new PricingOptions { Currency = "JORDAN" }));
    }
}
