using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using CafeOrdering.Application.Payments;
using CafeOrdering.Domain.Billing;

namespace CafeOrdering.Infrastructure.Payments;

public sealed class FakeVisaGatewayOptions
{
    /// <summary>Shared secret used to sign webhooks. Load from an environment variable / secret store - never hardcode.</summary>
    public string WebhookSecret { get; init; } = string.Empty;
    public string CheckoutBaseUrl { get; init; } = "https://pay.example.test/checkout";
    public TimeSpan WebhookTolerance { get; init; } = TimeSpan.FromMinutes(5);
}

/// <summary>
/// Development/test gateway with the same security shape as a real one: HMAC-SHA256 signed webhooks,
/// timestamp tolerance against replays, idempotency by event id. Replace with a Stripe/HyperPay adapter
/// that implements <see cref="IPaymentGateway"/> (verify THEIR signature scheme in ParseWebhook).
/// </summary>
public sealed class FakeVisaGateway : IPaymentGateway
{
    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    private readonly FakeVisaGatewayOptions _options;
    private readonly TimeProvider _clock;

    public FakeVisaGateway(FakeVisaGatewayOptions options, TimeProvider clock)
    {
        if (string.IsNullOrWhiteSpace(options.WebhookSecret) || options.WebhookSecret.Length < 32)
            throw new ArgumentException("WebhookSecret must be at least 32 characters.", nameof(options));
        _options = options;
        _clock = clock;
    }

    public Task<PaymentIntent> CreateIntentAsync(Guid invoiceId, decimal amount, string currency, CancellationToken ct = default)
    {
        var reference = "pi_" + Guid.NewGuid().ToString("N");
        return Task.FromResult(new PaymentIntent(reference, CheckoutUrl(reference)));
    }

    public string CheckoutUrl(string reference) => $"{_options.CheckoutBaseUrl.TrimEnd('/')}/{reference}";

    public GatewayPaymentResult ParseWebhook(string payload, string signatureHeader)
    {
        if (string.IsNullOrEmpty(payload) || string.IsNullOrEmpty(signatureHeader))
            throw new InvalidWebhookException("Missing payload or signature.");

        var expected = Encoding.UTF8.GetBytes(Sign(payload));
        var actual = Encoding.UTF8.GetBytes(signatureHeader.Trim());
        if (!CryptographicOperations.FixedTimeEquals(expected, actual))
            throw new InvalidWebhookException("Invalid signature.");

        WebhookBody? body;
        try { body = JsonSerializer.Deserialize<WebhookBody>(payload, Json); }
        catch (JsonException) { throw new InvalidWebhookException("Malformed payload."); }
        if (body is null || string.IsNullOrWhiteSpace(body.EventId) || string.IsNullOrWhiteSpace(body.Reference))
            throw new InvalidWebhookException("Malformed payload.");

        DateTimeOffset created;
        try { created = DateTimeOffset.FromUnixTimeSeconds(body.Created); }
        catch (ArgumentOutOfRangeException) { throw new InvalidWebhookException("Malformed timestamp."); }
        if ((_clock.GetUtcNow() - created).Duration() > _options.WebhookTolerance)
            throw new InvalidWebhookException("Webhook timestamp outside the tolerance window (possible replay).");

        var succeeded = body.Status switch
        {
            "succeeded" => true,
            "failed" => false,
            _ => throw new InvalidWebhookException("Unknown status.")
        };

        return new GatewayPaymentResult(body.EventId, body.Reference, body.Amount, body.Currency ?? string.Empty, succeeded, body.FailureReason);
    }

    /// <summary>"sha256=" + lowercase hex HMAC-SHA256 of the raw payload.</summary>
    public string Sign(string payload)
    {
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(_options.WebhookSecret));
        return "sha256=" + Convert.ToHexString(hmac.ComputeHash(Encoding.UTF8.GetBytes(payload))).ToLowerInvariant();
    }

    /// <summary>Builds a signed webhook (used by tests and by the development "simulate payment" endpoint).</summary>
    public (string Payload, string Signature) BuildSignedWebhook(
        string eventId, string reference, decimal amount, string currency, bool succeeded,
        string? failureReason = null, DateTimeOffset? createdAt = null)
    {
        var body = new WebhookBody
        {
            EventId = eventId,
            Reference = reference,
            Amount = amount,
            Currency = currency,
            Status = succeeded ? "succeeded" : "failed",
            FailureReason = failureReason,
            Created = (createdAt ?? _clock.GetUtcNow()).ToUnixTimeSeconds()
        };
        var payload = JsonSerializer.Serialize(body);
        return (payload, Sign(payload));
    }

    private sealed class WebhookBody
    {
        [JsonPropertyName("eventId")] public string EventId { get; set; } = string.Empty;
        [JsonPropertyName("reference")] public string Reference { get; set; } = string.Empty;
        [JsonPropertyName("amount")] public decimal Amount { get; set; }
        [JsonPropertyName("currency")] public string? Currency { get; set; }
        [JsonPropertyName("status")] public string Status { get; set; } = string.Empty;
        [JsonPropertyName("failureReason")] public string? FailureReason { get; set; }
        [JsonPropertyName("created")] public long Created { get; set; }
    }
}
