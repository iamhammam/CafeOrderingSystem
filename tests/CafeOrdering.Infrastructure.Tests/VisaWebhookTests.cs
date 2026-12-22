using CafeOrdering.Application.Payments;
using CafeOrdering.Application.Sessions;
using CafeOrdering.Domain.Audit;
using CafeOrdering.Domain.Common;
using CafeOrdering.Domain.Enums;
using CafeOrdering.Domain.Events;
using CafeOrdering.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CafeOrdering.Infrastructure.Tests;

public class VisaWebhookTests
{
    private sealed record Case(string Token, Guid TableId, PaymentIntent Intent, decimal Total, string Currency);

    /// <summary>Table 2: scanned, one order (2 x Latte), bill requested, card payment started.</summary>
    private static async Task<Case> ArrangeAsync(Env env)
    {
        var code = await env.TableCodeAsync(2);
        var tableId = await env.TableIdAsync(2);
        var latte = await env.MenuIdAsync("Latte");

        ScanResult scan;
        await using (var db = env.Db()) scan = await env.Sessions(db).ScanAsync(code, null);
        await using (var db = env.Db())
            await env.Sessions(db).PlaceOrderAsync(scan.SessionToken, new[] { new OrderRequestLine(latte, 2) });
        InvoiceSummary bill;
        await using (var db = env.Db()) bill = await env.Sessions(db).RequestBillAsync(scan.SessionToken);
        PaymentIntent intent;
        await using (var db = env.Db()) intent = await env.Visa(db).StartAsync(scan.SessionToken);

        return new Case(scan.SessionToken, tableId, intent, bill.Total, bill.Currency);
    }

    private static async Task<WebhookResult> SendAsync(Env env, (string Payload, string Signature) webhook)
    {
        await using var db = env.Db();
        return await env.Visa(db).HandleWebhookAsync(webhook.Payload, webhook.Signature);
    }

    private static async Task<(TableStatus Table, PaymentStatus Payment)> StateAsync(Env env, Guid tableId)
    {
        await using var db = env.Db();
        var table = await db.Tables.SingleAsync(t => t.Id == tableId);
        var invoice = await db.Invoices.SingleAsync();
        return (table.Status, invoice.PaymentStatus);
    }

    [Fact]
    public async Task Starting_a_card_payment_creates_one_attempt_and_is_idempotent()
    {
        using var env = await Env.CreateAsync();
        var c = await ArrangeAsync(env);

        Assert.StartsWith("pi_", c.Intent.Reference);
        Assert.Contains(c.Intent.Reference, c.Intent.CheckoutUrl);

        PaymentIntent again;
        await using (var db = env.Db()) again = await env.Visa(db).StartAsync(c.Token);
        Assert.Equal(c.Intent.Reference, again.Reference);

        await using var check = env.Db();
        var invoice = await check.Invoices.SingleAsync();
        Assert.Equal(PaymentMethod.Visa, invoice.PaymentMethod);
        Assert.Equal(c.Intent.Reference, invoice.PaymentReference);
        Assert.Equal(PaymentStatus.Unpaid, invoice.PaymentStatus);
    }

    [Fact]
    public async Task A_signed_success_callback_settles_the_invoice_without_any_staff_action()
    {
        using var env = await Env.CreateAsync();
        var c = await ArrangeAsync(env);
        var hook = env.Gateway.BuildSignedWebhook("evt_1", c.Intent.Reference, c.Total, c.Currency, true);

        var result = await SendAsync(env, hook);

        Assert.Equal(WebhookOutcome.Applied, result.Outcome);
        Assert.Equal((TableStatus.Closed, PaymentStatus.Paid), await StateAsync(env, c.TableId));

        await using var db = env.Db();
        var invoice = await db.Invoices.SingleAsync();
        Assert.Null(invoice.ConfirmedByUserId);
        Assert.NotNull(invoice.PaidAt);
        Assert.Equal(1, await db.ProcessedGatewayEvents.CountAsync());
        var log = await db.AuditLogs.SingleAsync(a => a.Action == AuditActions.PaymentGatewaySettled);
        Assert.Equal(AuditActorType.Gateway, log.ActorType);
        Assert.Contains(env.Dispatcher.Events.OfType<PaymentStatusChanged>(),
            e => e.Method == PaymentMethod.Visa && e.To == PaymentStatus.Paid); // "this table paid via Visa"
    }

    [Fact]
    public async Task Replayed_callbacks_are_duplicates_and_change_nothing()
    {
        using var env = await Env.CreateAsync();
        var c = await ArrangeAsync(env);
        var hook = env.Gateway.BuildSignedWebhook("evt_1", c.Intent.Reference, c.Total, c.Currency, true);
        await SendAsync(env, hook);

        var replay = await SendAsync(env, hook);
        var otherEventSameReference = await SendAsync(env,
            env.Gateway.BuildSignedWebhook("evt_2", c.Intent.Reference, c.Total, c.Currency, true));

        Assert.Equal(WebhookOutcome.Duplicate, replay.Outcome);
        Assert.Equal(WebhookOutcome.Duplicate, otherEventSameReference.Outcome);
        await using var db = env.Db();
        Assert.Equal(2, await db.ProcessedGatewayEvents.CountAsync());
        Assert.Equal(1, await db.AuditLogs.CountAsync(a => a.Action == AuditActions.PaymentGatewaySettled));
    }

    [Fact]
    public async Task Bad_signatures_and_tampered_bodies_are_refused()
    {
        using var env = await Env.CreateAsync();
        var c = await ArrangeAsync(env);
        var good = env.Gateway.BuildSignedWebhook("evt_1", c.Intent.Reference, c.Total, c.Currency, true);

        await using (var db = env.Db())
        {
            await Assert.ThrowsAsync<InvalidWebhookException>(() => env.Visa(db).HandleWebhookAsync(good.Payload, "sha256=deadbeef"));
        }
        await using (var db = env.Db())
        {
            var tampered = good.Payload.Replace(c.Total.ToString(System.Globalization.CultureInfo.InvariantCulture), "0.001");
            Assert.NotEqual(good.Payload, tampered);
            await Assert.ThrowsAsync<InvalidWebhookException>(() => env.Visa(db).HandleWebhookAsync(tampered, good.Signature));
        }
        Assert.Equal((TableStatus.Billing, PaymentStatus.Unpaid), await StateAsync(env, c.TableId));
    }

    [Fact]
    public async Task A_correctly_signed_callback_with_the_wrong_amount_is_rejected_and_not_marked_processed()
    {
        using var env = await Env.CreateAsync();
        var c = await ArrangeAsync(env);

        var result = await SendAsync(env, env.Gateway.BuildSignedWebhook("evt_1", c.Intent.Reference, c.Total - 0.001m, c.Currency, true));

        Assert.Equal(WebhookOutcome.Rejected, result.Outcome);
        Assert.Equal(DomainErrors.PaymentAmountMismatch, result.ErrorCode);
        Assert.Equal((TableStatus.Billing, PaymentStatus.Unpaid), await StateAsync(env, c.TableId));
        await using var db = env.Db();
        Assert.Equal(0, await db.ProcessedGatewayEvents.CountAsync());
    }

    [Fact]
    public async Task Old_webhooks_are_refused_as_replays()
    {
        using var env = await Env.CreateAsync();
        var c = await ArrangeAsync(env);
        var stale = env.Gateway.BuildSignedWebhook("evt_1", c.Intent.Reference, c.Total, c.Currency, true,
            createdAt: env.Clock.GetUtcNow().AddMinutes(-10));

        await using var db = env.Db();
        await Assert.ThrowsAsync<InvalidWebhookException>(() => env.Visa(db).HandleWebhookAsync(stale.Payload, stale.Signature));
    }

    [Fact]
    public async Task Unknown_references_are_reported_not_applied()
    {
        using var env = await Env.CreateAsync();
        await ArrangeAsync(env);

        var result = await SendAsync(env, env.Gateway.BuildSignedWebhook("evt_1", "pi_unknown", 1m, "JOD", true));

        Assert.Equal(WebhookOutcome.UnknownReference, result.Outcome);
    }

    [Fact]
    public async Task A_declined_card_keeps_the_table_billing_and_the_guest_can_retry_with_a_new_attempt()
    {
        using var env = await Env.CreateAsync();
        var c = await ArrangeAsync(env);

        var failed = await SendAsync(env, env.Gateway.BuildSignedWebhook("evt_1", c.Intent.Reference, c.Total, c.Currency, false, "Card declined"));
        Assert.Equal(WebhookOutcome.Applied, failed.Outcome);
        Assert.Equal((TableStatus.Billing, PaymentStatus.Failed), await StateAsync(env, c.TableId));

        PaymentIntent retry;
        await using (var db = env.Db()) retry = await env.Visa(db).StartAsync(c.Token);
        Assert.NotEqual(c.Intent.Reference, retry.Reference);

        var ok = await SendAsync(env, env.Gateway.BuildSignedWebhook("evt_2", retry.Reference, c.Total, c.Currency, true));
        Assert.Equal(WebhookOutcome.Applied, ok.Outcome);
        Assert.Equal((TableStatus.Closed, PaymentStatus.Paid), await StateAsync(env, c.TableId));
    }

    [Fact]
    public async Task A_late_callback_for_an_already_closed_session_is_audited_as_orphaned_money()
    {
        using var env = await Env.CreateAsync();
        var c = await ArrangeAsync(env);
        await SendAsync(env, env.Gateway.BuildSignedWebhook("evt_1", c.Intent.Reference, c.Total, c.Currency, true));
        await env.ServeAllOrdersAsync(c.TableId);
        var staffId = await env.UserIdAsync(UserRole.Staff);
        await using (var db = env.Db()) await env.Sessions(db).CompleteAndResetAsync(c.TableId, staffId);

        // a second charge for the same attempt arrives after the table was reset (e.g. double payment)
        var late = await SendAsync(env, env.Gateway.BuildSignedWebhook("evt_2", c.Intent.Reference, c.Total, c.Currency, true));

        Assert.Equal(WebhookOutcome.Orphaned, late.Outcome);
        await using var check = env.Db();
        Assert.Equal(1, await check.AuditLogs.CountAsync(a => a.Action == AuditActions.PaymentOrphaned));
        Assert.Equal(TableStatus.Available, (await check.Tables.SingleAsync(t => t.Id == c.TableId)).Status);
    }
}
