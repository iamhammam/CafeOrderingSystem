using System.Text.Json;
using CafeOrdering.Infrastructure.Payments;

namespace CafeOrdering.Api.Tests;

public class PaymentApiTests : IClassFixture<ApiFixture>
{
    private readonly TestApi _api;

    public PaymentApiTests(ApiFixture fixture) => _api = fixture.Api;

    private sealed record VisaCase(string Token, Guid TableId, string Reference, decimal Total, string Currency);

    private async Task<VisaCase> ArrangeAsync(int table)
    {
        var tableId = await _api.TableId(table);
        var (token, _) = await _api.ScanAsync(table);
        var order = await _api.OrderAsync(token, ("Latte", 2));
        await _api.ServeAsync(order);
        using var guest = _api.Client(sessionToken: token);
        var bill = await _api.PostAsync(guest, "/api/public/bill");
        var visa = await _api.PostAsync(guest, "/api/public/payment/visa");
        Assert.Equal(200, visa.Http);
        return new VisaCase(token, tableId, visa.Body.GetProperty("reference").GetString()!,
            bill.Body.GetProperty("total").GetDecimal(), bill.Body.GetProperty("currency").GetString()!);
    }

    private async Task<ApiResult> SendWebhook((string Payload, string Signature) hook)
    {
        using var gateway = _api.Client();
        return await _api.PostRawAsync(gateway, "/api/webhooks/visa", hook.Payload, hook.Signature);
    }

    [Fact]
    public async Task Visa_payment_settles_the_table_without_any_staff_action()
    {
        var c = await ArrangeAsync(1);
        using var guest = _api.Client(sessionToken: c.Token);
        using var staff = await _api.StaffAsync("sami");

        var simulated = await _api.PostAsync(_api.Client(), "/api/dev/visa/simulate", new { reference = c.Reference });

        Assert.Equal(200, simulated.Http);
        Assert.Equal("Applied", simulated.Body.GetProperty("outcome").GetString());
        var view = await _api.GetAsync(guest, "/api/public/session");
        Assert.Equal("Paid", view.Body.GetProperty("invoice").GetProperty("status").GetString());
        Assert.Equal("Visa", view.Body.GetProperty("invoice").GetProperty("method").GetString());

        var board = await _api.GetAsync(staff, "/api/floor/tables");
        var row = board.Body.EnumerateArray().First(t => t.GetProperty("tableNumber").GetInt32() == 1);
        Assert.Equal("Closed", row.GetProperty("status").GetString());
        Assert.Equal("Visa", row.GetProperty("paymentMethod").GetString());

        // staff only has to reset the table
        Assert.Equal(204, (await _api.PostAsync(staff, $"/api/floor/tables/{c.TableId}/complete-reset")).Http);
    }

    [Fact]
    public async Task The_webhook_endpoint_accepts_a_signed_callback_and_is_idempotent()
    {
        var c = await ArrangeAsync(2);
        var gateway = TestApi.ExternalGateway();
        var hook = gateway.BuildSignedWebhook("evt_a", c.Reference, c.Total, c.Currency, true);

        var first = await SendWebhook(hook);
        var replay = await SendWebhook(hook);

        Assert.Equal(200, first.Http);
        Assert.Equal("Applied", first.Body.GetProperty("outcome").GetString());
        Assert.Equal(200, replay.Http);
        Assert.Equal("Duplicate", replay.Body.GetProperty("outcome").GetString());
    }

    [Fact]
    public async Task Forged_stale_or_unsigned_callbacks_are_refused()
    {
        var c = await ArrangeAsync(3);
        var gateway = TestApi.ExternalGateway();
        var good = gateway.BuildSignedWebhook("evt_b", c.Reference, c.Total, c.Currency, true);

        var badSignature = await SendWebhook((good.Payload, "sha256=deadbeef"));
        Assert.Equal(400, badSignature.Http);
        Assert.Equal("invalid_webhook", badSignature.Code);

        using var raw = _api.Client();
        var unsigned = await _api.PostRawAsync(raw, "/api/webhooks/visa", good.Payload, null);
        Assert.Equal(400, unsigned.Http);

        var stale = gateway.BuildSignedWebhook("evt_c", c.Reference, c.Total, c.Currency, true, createdAt: DateTimeOffset.UtcNow.AddMinutes(-10));
        Assert.Equal(400, (await SendWebhook(stale)).Http);

        using var guest = _api.Client(sessionToken: c.Token);
        var view = await _api.GetAsync(guest, "/api/public/session");
        Assert.Equal("Unpaid", view.Body.GetProperty("invoice").GetProperty("status").GetString()); // nothing was applied
    }

    [Fact]
    public async Task A_correctly_signed_callback_with_the_wrong_amount_is_unprocessable()
    {
        var c = await ArrangeAsync(4);
        var gateway = TestApi.ExternalGateway();

        var result = await SendWebhook(gateway.BuildSignedWebhook("evt_d", c.Reference, c.Total - 0.001m, c.Currency, true));

        Assert.Equal(422, result.Http);
        Assert.Equal("payment_amount_mismatch", result.Code);
        using var guest = _api.Client(sessionToken: c.Token);
        var view = await _api.GetAsync(guest, "/api/public/session");
        Assert.Equal("Unpaid", view.Body.GetProperty("invoice").GetProperty("status").GetString());
    }

    [Fact]
    public async Task Unknown_references_are_404()
    {
        var gateway = TestApi.ExternalGateway();
        var result = await SendWebhook(gateway.BuildSignedWebhook("evt_e", "pi_does_not_exist", 1m, "JOD", true));
        Assert.Equal(404, result.Http);
        Assert.Equal("unknown_reference", result.Code);
    }

    [Fact]
    public async Task A_declined_card_can_be_retried_with_a_new_attempt()
    {
        var c = await ArrangeAsync(5);
        using var guest = _api.Client(sessionToken: c.Token);

        var declined = await _api.PostAsync(_api.Client(), "/api/dev/visa/simulate",
            new { reference = c.Reference, succeeded = false, failureReason = "Card declined" });
        Assert.Equal("Applied", declined.Body.GetProperty("outcome").GetString());

        var view = await _api.GetAsync(guest, "/api/public/session");
        Assert.Equal("Failed", view.Body.GetProperty("invoice").GetProperty("status").GetString());

        var retry = await _api.PostAsync(guest, "/api/public/payment/visa");
        Assert.Equal(200, retry.Http);
        var newReference = retry.Body.GetProperty("reference").GetString()!;
        Assert.NotEqual(c.Reference, newReference);

        var ok = await _api.PostAsync(_api.Client(), "/api/dev/visa/simulate", new { reference = newReference });
        Assert.Equal("Applied", ok.Body.GetProperty("outcome").GetString());
    }

    [Fact]
    public async Task Starting_a_card_payment_needs_a_bill_and_is_idempotent()
    {
        var (token, _) = await _api.ScanAsync(6);
        using var guest = _api.Client(sessionToken: token);

        var early = await _api.PostAsync(guest, "/api/public/payment/visa");
        Assert.Equal(409, early.Http);
        Assert.Equal("session_not_in_billing", early.Code);

        await _api.OrderAsync(token, ("Espresso", 1));
        await _api.PostAsync(guest, "/api/public/bill");
        var one = await _api.PostAsync(guest, "/api/public/payment/visa");
        var two = await _api.PostAsync(guest, "/api/public/payment/visa");
        Assert.Equal(one.Body.GetProperty("reference").GetString(), two.Body.GetProperty("reference").GetString());
        Assert.StartsWith("https://", one.Body.GetProperty("checkoutUrl").GetString());

        using var bogus = _api.Client(sessionToken: "this-token-does-not-exist-0123456789abcdef");
        Assert.Equal(404, (await _api.PostAsync(bogus, "/api/public/payment/visa")).Http);
    }
}
