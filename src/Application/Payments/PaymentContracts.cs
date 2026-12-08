using CafeOrdering.Domain.Billing;

namespace CafeOrdering.Application.Payments;

public sealed record PaymentIntent(string Reference, string CheckoutUrl);

/// <summary>Port to the card gateway (Stripe, HyperPay, ...). Phase 2 ships a signed fake for development.</summary>
public interface IPaymentGateway
{
    Task<PaymentIntent> CreateIntentAsync(Guid invoiceId, decimal amount, string currency, CancellationToken ct = default);
    string CheckoutUrl(string reference);

    /// <summary>Verifies signature + freshness and normalises the callback. Throws <see cref="InvalidWebhookException"/>.</summary>
    GatewayPaymentResult ParseWebhook(string payload, string signatureHeader);
}

public sealed class InvalidWebhookException : Exception
{
    public InvalidWebhookException(string message) : base(message) { }
}

public enum WebhookOutcome
{
    Applied = 0,
    Duplicate = 1,
    UnknownReference = 2,
    /// <summary>Money arrived for a session that was already closed - needs manual reconciliation (audited).</summary>
    Orphaned = 3,
    /// <summary>Valid signature but the domain refused it (e.g. amount mismatch). Not marked processed.</summary>
    Rejected = 4
}

public sealed record WebhookResult(WebhookOutcome Outcome, string? ErrorCode = null);

public interface IVisaPaymentService
{
    /// <summary>Creates (or returns the in-flight) card payment attempt for the guest's current invoice.</summary>
    Task<PaymentIntent> StartAsync(string sessionToken, CancellationToken ct = default);

    Task<WebhookResult> HandleWebhookAsync(string payload, string signatureHeader, CancellationToken ct = default);
}
