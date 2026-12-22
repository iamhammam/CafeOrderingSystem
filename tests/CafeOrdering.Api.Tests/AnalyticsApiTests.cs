using System.Text.Json;

namespace CafeOrdering.Api.Tests;

/// <summary>Own fixture (own database) so the absolute numbers below are exact.</summary>
public class AnalyticsApiTests : IClassFixture<ApiFixture>
{
    private readonly TestApi _api;

    public AnalyticsApiTests(ApiFixture fixture) => _api = fixture.Api;

    private static JsonElement ByMethod(JsonElement report, string method) =>
        report.GetProperty("revenue").GetProperty("byMethod").EnumerateArray().First(m => m.GetProperty("method").GetString() == method);

    private static decimal Revenue(ApiResult result) =>
        result.Body.GetProperty("report").GetProperty("revenue").GetProperty("total").GetDecimal();

    [Fact]
    public async Task Revenue_methods_items_timing_staff_accountability_and_filters_over_real_activity()
    {
        // table 1: cash confirmed by Sami; table 2: card paid through the gateway
        var tableOne = await _api.TableId(1);
        var (cashToken, _) = await _api.ScanAsync(1);
        var cashOrder = await _api.OrderAsync(cashToken, ("Latte", 2));
        await _api.ServeAsync(cashOrder);
        using var cashGuest = _api.Client(sessionToken: cashToken);
        var cashBill = await _api.PostAsync(cashGuest, "/api/public/bill");
        await _api.PostAsync(cashGuest, "/api/public/payment/method", new { method = "Cash" });
        using var sami = await _api.StaffAsync("sami");
        Assert.Equal(204, (await _api.PostAsync(sami, $"/api/floor/tables/{tableOne}/confirm-cash")).Http);
        var cash = cashBill.Body.GetProperty("total").GetDecimal();

        var (visaToken, _) = await _api.ScanAsync(2);
        var visaOrder = await _api.OrderAsync(visaToken, ("Espresso", 1));
        await _api.ServeAsync(visaOrder);
        using var visaGuest = _api.Client(sessionToken: visaToken);
        var visaBill = await _api.PostAsync(visaGuest, "/api/public/bill");
        var intent = await _api.PostAsync(visaGuest, "/api/public/payment/visa");
        await _api.PostAsync(_api.Client(), "/api/dev/visa/simulate", new { reference = intent.Body.GetProperty("reference").GetString() });
        var visa = visaBill.Body.GetProperty("total").GetDecimal();

        using var manager = await _api.StaffAsync("manager");
        var result = await _api.GetAsync(manager, "/api/manager/analytics");

        Assert.Equal(200, result.Http);
        var report = result.Body.GetProperty("report");
        Assert.Equal(cash + visa, report.GetProperty("revenue").GetProperty("total").GetDecimal());
        Assert.Equal(2, report.GetProperty("revenue").GetProperty("paidCount").GetInt32());
        Assert.Equal(cash, ByMethod(report, "Cash").GetProperty("total").GetDecimal());
        Assert.Equal(visa, ByMethod(report, "Visa").GetProperty("total").GetDecimal());
        Assert.Equal(0m, ByMethod(report, "CliQ").GetProperty("total").GetDecimal());
        Assert.Equal(1, report.GetProperty("daily").GetArrayLength());
        Assert.False(string.IsNullOrEmpty(result.Body.GetProperty("timeZone").GetString()));

        Assert.Equal("Latte", report.GetProperty("topItems")[0].GetProperty("name").GetString());
        Assert.Equal(2, report.GetProperty("topItems")[0].GetProperty("quantity").GetInt32());
        Assert.Equal(2, report.GetProperty("timing").GetProperty("servedCount").GetInt32());
        Assert.Equal(2, report.GetProperty("orders").GetProperty("served").GetInt32());

        var samiRow = report.GetProperty("staff").EnumerateArray().First(s => s.GetProperty("name").GetString()!.StartsWith("Sami"));
        Assert.Equal(2, samiRow.GetProperty("ordersServed").GetInt32());
        Assert.Equal(1, samiRow.GetProperty("paymentsConfirmed").GetInt32()); // the card payment has no cashier
        Assert.Equal(cash, samiRow.GetProperty("amountConfirmed").GetDecimal());
        Assert.Equal(new[] { 1, 2 }, samiRow.GetProperty("tablesHandled").EnumerateArray().Select(t => t.GetInt32()).ToArray());
        var bassamRow = report.GetProperty("staff").EnumerateArray().First(s => s.GetProperty("name").GetString()!.StartsWith("Bassam"));
        Assert.Equal(2, bassamRow.GetProperty("ordersPrepared").GetInt32());

        // filters
        Assert.Equal(visa, Revenue(await _api.GetAsync(manager, "/api/manager/analytics?method=Visa")));
        Assert.Equal(cash, Revenue(await _api.GetAsync(manager, "/api/manager/analytics?method=Cash")));
        Assert.Equal(0m, Revenue(await _api.GetAsync(manager, "/api/manager/analytics?paymentStatus=Unpaid")));

        var lina = await _api.UserId("Lina");
        var forLina = await _api.GetAsync(manager, $"/api/manager/analytics?staffId={lina}");
        Assert.Equal(0m, Revenue(forLina));
        Assert.Equal(1, forLina.Body.GetProperty("report").GetProperty("staff").GetArrayLength());

        var forSami = await _api.GetAsync(manager, $"/api/manager/analytics?staffId={await _api.UserId("Sami")}");
        Assert.Equal(cash + visa, Revenue(forSami)); // both tables are Sami's

        var cancelled = await _api.GetAsync(manager, "/api/manager/analytics?orderStatus=Cancelled");
        Assert.Equal(0, cancelled.Body.GetProperty("report").GetProperty("orders").GetProperty("served").GetInt32());
    }
}
