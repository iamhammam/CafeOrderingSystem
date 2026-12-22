using CafeOrdering.Api.Infrastructure;
using CafeOrdering.Application.Common;
using CafeOrdering.Application.Payments;
using CafeOrdering.Infrastructure.Payments;
using CafeOrdering.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CafeOrdering.Api.Endpoints;

public sealed record SimulateVisaRequest(string Reference, bool? Succeeded, decimal? Amount, string? EventId, string? FailureReason);

public static class WebhookEndpoints
{
    public const string SignatureHeader = "X-Signature";

    public static void Map(IEndpointRouteBuilder app, bool simulatorEnabled)
    {
        // The gateway calls this. Authenticity = HMAC signature (verified in the gateway adapter), not a login.
        app.MapPost("/api/webhooks/visa", async (HttpContext http, IVisaPaymentService visa, CancellationToken ct) =>
        {
            using var reader = new StreamReader(http.Request.Body);
            var payload = await reader.ReadToEndAsync(ct);
            var signature = http.Request.Headers[SignatureHeader].ToString();

            var result = await visa.HandleWebhookAsync(payload, signature, ct); // InvalidWebhookException -> 400

            return result.Outcome switch
            {
                WebhookOutcome.Applied or WebhookOutcome.Duplicate or WebhookOutcome.Orphaned =>
                    Results.Ok(new { outcome = result.Outcome.ToString() }),
                WebhookOutcome.UnknownReference =>
                    Problems.Result(http, 404, "unknown_reference", "Unknown payment reference."),
                _ => Problems.Result(http, 422, result.ErrorCode ?? "rejected", "The payment notification was rejected.")
            };
        }).AllowAnonymous().RequireRateLimiting("webhook");

        if (!simulatorEnabled) return;

        // DEV/TEST ONLY: plays the role of the gateway (builds a correctly signed webhook for a real attempt).
        app.MapPost("/api/dev/visa/simulate", async (SimulateVisaRequest body, CafeDbContext db, FakeVisaGateway gateway, IVisaPaymentService visa, CancellationToken ct) =>
        {
            var invoice = await db.Invoices.AsNoTracking()
                .Where(i => i.PaymentReference == body.Reference)
                .Select(i => new { i.TotalAmount, i.Currency })
                .FirstOrDefaultAsync(ct) ?? throw new NotFoundException("Unknown payment reference.");

            var hook = gateway.BuildSignedWebhook(
                body.EventId ?? "evt_" + Guid.NewGuid().ToString("N"), body.Reference,
                body.Amount ?? invoice.TotalAmount, invoice.Currency, body.Succeeded ?? true, body.FailureReason);

            return Results.Ok(await visa.HandleWebhookAsync(hook.Payload, hook.Signature, ct));
        }).AllowAnonymous();
    }
}
