using System.Text.Json;
using CafeOrdering.Application.Abstractions;
using CafeOrdering.Application.Common;
using CafeOrdering.Application.Payments;
using CafeOrdering.Domain.Audit;
using CafeOrdering.Domain.Common;
using CafeOrdering.Domain.Enums;
using CafeOrdering.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CafeOrdering.Infrastructure.Payments;

public sealed class VisaPaymentService : IVisaPaymentService
{
    private readonly CafeDbContext _db;
    private readonly ITableRepository _tables;
    private readonly IPaymentGateway _gateway;
    private readonly TimeProvider _clock;

    public VisaPaymentService(CafeDbContext db, ITableRepository tables, IPaymentGateway gateway, TimeProvider clock)
    {
        _db = db;
        _tables = tables;
        _gateway = gateway;
        _clock = clock;
    }

    public async Task<PaymentIntent> StartAsync(string sessionToken, CancellationToken ct = default)
    {
        var table = await _tables.GetBySessionTokenAsync(sessionToken, ct) ?? throw new NotFoundException("Session not found.");
        var session = table.CurrentSession;
        if (session is null || !session.AcceptsToken(sessionToken)) throw new NotFoundException("Session not found.");

        var invoice = session.Invoice
            ?? throw new DomainException(DomainErrors.SessionNotInBilling, "Request the bill first.");

        // Double-tap / page refresh: hand back the attempt that is already in flight instead of creating a second one.
        if (invoice.PaymentMethod == PaymentMethod.Visa && invoice.PaymentStatus == PaymentStatus.Unpaid && invoice.PaymentReference is not null)
            return new PaymentIntent(invoice.PaymentReference, _gateway.CheckoutUrl(invoice.PaymentReference));

        table.ChoosePaymentMethod(PaymentMethod.Visa, _clock.GetUtcNow());
        var intent = await _gateway.CreateIntentAsync(invoice.Id, invoice.TotalAmount, invoice.Currency, ct);
        table.AttachGatewayReference(intent.Reference);
        await _db.SaveChangesAsync(ct);
        return intent;
    }

    public async Task<WebhookResult> HandleWebhookAsync(string payload, string signatureHeader, CancellationToken ct = default)
    {
        var result = _gateway.ParseWebhook(payload, signatureHeader); // throws InvalidWebhookException on bad signature / replay

        // 1) Primary idempotency guard.
        if (await _db.ProcessedGatewayEvents.AnyAsync(e => e.EventId == result.EventId, ct))
            return new WebhookResult(WebhookOutcome.Duplicate);

        var lookup = await _tables.LookupPaymentReferenceAsync(result.Reference, ct);
        if (lookup is null) return new WebhookResult(WebhookOutcome.UnknownReference);

        var now = _clock.GetUtcNow();

        // 2) Late callback for a session that is already closed: money arrived for nothing -> audit for manual reconciliation.
        var table = lookup.SessionExpired ? null : await _tables.GetByIdAsync(lookup.TableId, ct);
        if (table is null || table.CurrentSession?.Id != lookup.SessionId)
        {
            _db.ProcessedGatewayEvents.Add(new ProcessedGatewayEvent(result.EventId, result.Reference, WebhookOutcome.Orphaned.ToString(), now));
            _db.AuditLogs.Add(AuditLog.Create(AuditActorType.Gateway, null, AuditActions.PaymentOrphaned, "Invoice", null,
                JsonSerializer.Serialize(new { reference = result.Reference, eventId = result.EventId, amount = result.Amount, currency = result.Currency, succeeded = result.Succeeded }),
                now));
            return await SaveProcessedAsync(result.EventId, WebhookOutcome.Orphaned, ct);
        }

        // 3) Apply to the aggregate. The domain verifies method, reference, amount and currency.
        GatewayApplyResult applied;
        try
        {
            applied = table.ApplyVisaGatewayResult(result, now);
        }
        catch (DomainException ex)
        {
            return new WebhookResult(WebhookOutcome.Rejected, ex.Code); // not marked processed: stays visible for investigation
        }

        var outcome = applied == GatewayApplyResult.Applied ? WebhookOutcome.Applied : WebhookOutcome.Duplicate;
        _db.ProcessedGatewayEvents.Add(new ProcessedGatewayEvent(result.EventId, result.Reference, outcome.ToString(), now));
        return await SaveProcessedAsync(result.EventId, outcome, ct);
    }

    private async Task<WebhookResult> SaveProcessedAsync(string eventId, WebhookOutcome outcome, CancellationToken ct)
    {
        try
        {
            await _db.SaveChangesAsync(ct);
            return new WebhookResult(outcome);
        }
        catch (DbUpdateException)
        {
            // Two deliveries of the same event raced: the other one won (primary key on EventId) -> this one is a duplicate.
            _db.ChangeTracker.Clear();
            if (await _db.ProcessedGatewayEvents.AnyAsync(e => e.EventId == eventId, ct))
                return new WebhookResult(WebhookOutcome.Duplicate);
            throw;
        }
    }
}
