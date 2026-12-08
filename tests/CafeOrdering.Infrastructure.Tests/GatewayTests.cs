using CafeOrdering.Application.Payments;
using CafeOrdering.Infrastructure.Payments;

namespace CafeOrdering.Infrastructure.Tests;

public class GatewayTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 10, 0, 0, TimeSpan.Zero);

    private static FakeVisaGateway Gateway(string secret = Env.Secret) =>
        new(new FakeVisaGatewayOptions { WebhookSecret = secret }, new FixedTimeProvider(Now));

    [Fact]
    public void A_signed_webhook_round_trips()
    {
        var gw = Gateway();
        var (payload, signature) = gw.BuildSignedWebhook("evt_1", "pi_1", 10.527m, "JOD", true);

        var result = gw.ParseWebhook(payload, signature);

        Assert.Equal("evt_1", result.EventId);
        Assert.Equal("pi_1", result.Reference);
        Assert.Equal(10.527m, result.Amount);
        Assert.Equal("JOD", result.Currency);
        Assert.True(result.Succeeded);
    }

    [Fact]
    public void Failure_status_and_reason_are_parsed()
    {
        var gw = Gateway();
        var (payload, signature) = gw.BuildSignedWebhook("evt_1", "pi_1", 1m, "JOD", false, "Insufficient funds");

        var result = gw.ParseWebhook(payload, signature);

        Assert.False(result.Succeeded);
        Assert.Equal("Insufficient funds", result.FailureReason);
    }

    [Fact]
    public void A_webhook_signed_with_another_secret_is_refused()
    {
        var attacker = Gateway("attacker-secret-that-is-long-enough-0123456789");
        var (payload, signature) = attacker.BuildSignedWebhook("evt_1", "pi_1", 1m, "JOD", true);

        Assert.Throws<InvalidWebhookException>(() => Gateway().ParseWebhook(payload, signature));
    }

    [Theory]
    [InlineData("", "sha256=abc")]
    [InlineData("{}", "")]
    public void Missing_parts_are_refused(string payload, string signature)
    {
        Assert.Throws<InvalidWebhookException>(() => Gateway().ParseWebhook(payload, signature));
    }

    [Fact]
    public void Signed_but_malformed_or_unknown_status_payloads_are_refused()
    {
        var gw = Gateway();
        var created = Now.ToUnixTimeSeconds();

        var malformed = "not json";
        Assert.Throws<InvalidWebhookException>(() => gw.ParseWebhook(malformed, gw.Sign(malformed)));

        var weird = $"{{\"eventId\":\"e\",\"reference\":\"r\",\"amount\":1,\"currency\":\"JOD\",\"status\":\"weird\",\"created\":{created}}}";
        Assert.Throws<InvalidWebhookException>(() => gw.ParseWebhook(weird, gw.Sign(weird)));

        var noEvent = $"{{\"reference\":\"r\",\"amount\":1,\"currency\":\"JOD\",\"status\":\"succeeded\",\"created\":{created}}}";
        Assert.Throws<InvalidWebhookException>(() => gw.ParseWebhook(noEvent, gw.Sign(noEvent)));
    }

    [Fact]
    public void Weak_webhook_secrets_are_not_accepted()
    {
        Assert.Throws<ArgumentException>(() => Gateway("short"));
        Assert.Throws<ArgumentException>(() => Gateway(""));
    }
}
