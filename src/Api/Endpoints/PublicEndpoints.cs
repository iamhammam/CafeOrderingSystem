using CafeOrdering.Api.Infrastructure;
using CafeOrdering.Api.Queries;
using CafeOrdering.Application.Payments;
using CafeOrdering.Application.Sessions;
using CafeOrdering.Domain.Enums;
using CafeOrdering.Infrastructure.Persistence;

namespace CafeOrdering.Api.Endpoints;

public sealed record JoinRequest(string? Pin);
public sealed record OrderLineRequest(Guid MenuItemId, int Quantity, string? Notes);
public sealed record PlaceOrderRequest(List<OrderLineRequest>? Lines);
public sealed record ServiceRequestRequest(ServiceRequestType Type, string? Note);
public sealed record PaymentMethodRequest(PaymentMethod Method);

/// <summary>
/// Guest endpoints: no account. The guest proves who they are with the session token (X-Session-Token) that was
/// created by scanning the table QR. Totals and prices are never accepted from the client.
/// </summary>
public static class PublicEndpoints
{
    public static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/public").WithTags("Guest").AllowAnonymous();

        g.MapGet("/menu", async (CafeDbContext db, CancellationToken ct) =>
            Results.Ok(await ReadModels.MenuAsync(db, ct))).RequireRateLimiting("public");

        // QR scan: starts a NEW session (new unguessable token) on an Available table, refuses otherwise.
        g.MapPost("/tables/{code}/scan", async (string code, TableSessionService svc, CancellationToken ct) =>
            Results.Ok(await svc.ScanAsync(code, ct))).RequireRateLimiting("scan");

        // Companion joins an occupied table with the PIN (strictly rate-limited per client + table).
        g.MapPost("/tables/{code}/join", async (string code, JoinRequest body, TableSessionService svc, CancellationToken ct) =>
            Results.Ok(new { sessionToken = await svc.JoinAsync(code, body.Pin ?? string.Empty, ct) })).RequireRateLimiting("join");

        g.MapGet("/session", async (HttpContext http, CafeDbContext db, CliQOptions cliq, CancellationToken ct) =>
            Results.Ok(await ReadModels.SessionAsync(db, SessionHeader.Require(http), cliq, ct))).RequireRateLimiting("public");

        g.MapPost("/orders", async (HttpContext http, PlaceOrderRequest body, TableSessionService svc, CancellationToken ct) =>
        {
            var lines = (body.Lines ?? new List<OrderLineRequest>())
                .Select(l => new OrderRequestLine(l.MenuItemId, l.Quantity, l.Notes)).ToList();
            if (lines.Count > 30) return Problems.Result(http, 400, "validation_failed", "An order can contain at most 30 lines.");
            var id = await svc.PlaceOrderAsync(SessionHeader.Require(http), lines, ct);
            return Results.Ok(new { orderId = id });
        }).RequireRateLimiting("public");

        g.MapPost("/service-requests", async (HttpContext http, ServiceRequestRequest body, TableSessionService svc, CancellationToken ct) =>
            Results.Ok(new { requestId = await svc.RequestServiceAsync(SessionHeader.Require(http), body.Type, body.Note, ct) }))
            .RequireRateLimiting("public");

        g.MapPost("/bill", async (HttpContext http, TableSessionService svc, CancellationToken ct) =>
            Results.Ok(await svc.RequestBillAsync(SessionHeader.Require(http), ct))).RequireRateLimiting("public");

        g.MapPost("/bill/reopen", async (HttpContext http, TableSessionService svc, CancellationToken ct) =>
        {
            await svc.ReopenOrderingAsync(SessionHeader.Require(http), ct);
            return Results.NoContent();
        }).RequireRateLimiting("public");

        // Cash or CliQ. The guest can only *announce* the method; only staff can settle it.
        g.MapPost("/payment/method", async (HttpContext http, PaymentMethodRequest body, TableSessionService svc, CancellationToken ct) =>
            Results.Ok(await svc.ChoosePaymentMethodAsync(SessionHeader.Require(http), body.Method, ct))).RequireRateLimiting("public");

        g.MapPost("/payment/visa", async (HttpContext http, IVisaPaymentService visa, CancellationToken ct) =>
            Results.Ok(await visa.StartAsync(SessionHeader.Require(http), ct))).RequireRateLimiting("public");
    }
}
