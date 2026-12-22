using System.Security.Claims;
using CafeOrdering.Api.Infrastructure;
using CafeOrdering.Api.Queries;
using CafeOrdering.Application.Management;
using CafeOrdering.Application.Orders;
using CafeOrdering.Application.Sessions;
using CafeOrdering.Infrastructure.Persistence;

namespace CafeOrdering.Api.Endpoints;

public sealed record ReasonRequest(string? Reason);
public sealed record CliQConfirmRequest(string? Reference);

/// <summary>
/// Barista / waiter / cashier endpoints. Policies are a first filter; the domain re-checks the role on every action
/// (so even a mistake here can not let a barista settle a payment).
/// </summary>
public static class StaffEndpoints
{
    public static void Map(IEndpointRouteBuilder app)
    {
        // ------------------------------------------------------------ kitchen (barista, staff, manager)
        var kitchen = app.MapGroup("/api/kitchen").WithTags("Kitchen").RequireAuthorization("KitchenView");

        kitchen.MapGet("/orders", async (CafeDbContext db, CancellationToken ct) =>
            Results.Ok(await ReadModels.KitchenQueueAsync(db, ct)));

        kitchen.MapPost("/orders/{id:guid}/start", async (Guid id, ClaimsPrincipal user, OrderWorkflowService svc, CancellationToken ct) =>
        {
            await svc.StartPreparingAsync(id, user.UserId(), ct);
            return Results.NoContent();
        }).RequireAuthorization("Prepare");

        kitchen.MapPost("/orders/{id:guid}/ready", async (Guid id, ClaimsPrincipal user, OrderWorkflowService svc, CancellationToken ct) =>
        {
            await svc.MarkReadyAsync(id, user.UserId(), ct);
            return Results.NoContent();
        }).RequireAuthorization("Prepare");

        // Baristas and staff can mark an item out of stock (the menu then shows it as unavailable instantly).
        kitchen.MapGet("/menu", async (CafeDbContext db, CancellationToken ct) => Results.Ok(await ReadModels.MenuAsync(db, ct)));

        kitchen.MapPost("/menu/{id:guid}/availability", async (Guid id, AvailabilityRequest body, ClaimsPrincipal user, MenuAdminService svc, CancellationToken ct) =>
        {
            await svc.SetAvailabilityAsync(user.UserId(), id, body.IsAvailable, ct);
            return Results.NoContent();
        });

        // ------------------------------------------------------------ floor / cashier (staff, manager)
        var floor = app.MapGroup("/api/floor").WithTags("Floor").RequireAuthorization("Floor");

        floor.MapGet("/tables", async (CafeDbContext db, CancellationToken ct) =>
            Results.Ok(await ReadModels.TableBoardAsync(db, ct)));

        floor.MapGet("/tables/{id:guid}", async (Guid id, CafeDbContext db, CancellationToken ct) =>
            Results.Ok(await ReadModels.TableDetailAsync(db, id, ct)));

        floor.MapGet("/service-requests", async (CafeDbContext db, CancellationToken ct) =>
            Results.Ok(await ReadModels.OpenServiceRequestsAsync(db, ct)));

        floor.MapPost("/orders/{id:guid}/serve", async (Guid id, ClaimsPrincipal user, OrderWorkflowService svc, CancellationToken ct) =>
        {
            await svc.MarkServedAsync(id, user.UserId(), ct);
            return Results.NoContent();
        });

        floor.MapPost("/orders/{id:guid}/cancel", async (Guid id, ReasonRequest body, ClaimsPrincipal user, OrderWorkflowService svc, CancellationToken ct) =>
        {
            await svc.CancelOrderAsync(id, user.UserId(), body.Reason ?? string.Empty, ct);
            return Results.NoContent();
        });

        floor.MapPost("/orders/{orderId:guid}/items/{itemId:guid}/cancel",
            async (Guid orderId, Guid itemId, ReasonRequest body, ClaimsPrincipal user, OrderWorkflowService svc, CancellationToken ct) =>
            {
                await svc.CancelItemAsync(orderId, itemId, user.UserId(), body.Reason ?? string.Empty, ct);
                return Results.NoContent();
            });

        floor.MapPost("/service-requests/{id:guid}/acknowledge", async (Guid id, ClaimsPrincipal user, OrderWorkflowService svc, CancellationToken ct) =>
        {
            await svc.AcknowledgeServiceRequestAsync(id, user.UserId(), ct);
            return Results.NoContent();
        });

        floor.MapPost("/service-requests/{id:guid}/resolve", async (Guid id, ClaimsPrincipal user, OrderWorkflowService svc, CancellationToken ct) =>
        {
            await svc.ResolveServiceRequestAsync(id, user.UserId(), ct);
            return Results.NoContent();
        });

        // ---- settlement: only staff/manager can confirm money and reset the table
        floor.MapPost("/tables/{id:guid}/confirm-cash", async (Guid id, ClaimsPrincipal user, TableSessionService svc, CancellationToken ct) =>
        {
            await svc.ConfirmCashAsync(id, user.UserId(), ct);
            return Results.NoContent();
        });

        floor.MapPost("/tables/{id:guid}/confirm-cliq", async (Guid id, CliQConfirmRequest body, ClaimsPrincipal user, TableSessionService svc, CancellationToken ct) =>
        {
            await svc.ConfirmCliQAsync(id, user.UserId(), body.Reference, ct);
            return Results.NoContent();
        });

        floor.MapPost("/tables/{id:guid}/reject-cliq", async (Guid id, ReasonRequest body, ClaimsPrincipal user, OrderWorkflowService svc, CancellationToken ct) =>
        {
            await svc.RejectCliQAsync(id, user.UserId(), body.Reason ?? string.Empty, ct);
            return Results.NoContent();
        });

        floor.MapPost("/tables/{id:guid}/cancel-visa-attempt", async (Guid id, ClaimsPrincipal user, OrderWorkflowService svc, CancellationToken ct) =>
        {
            await svc.CancelVisaAttemptAsync(id, user.UserId(), ct);
            return Results.NoContent();
        });

        floor.MapPost("/tables/{id:guid}/complete-reset", async (Guid id, ClaimsPrincipal user, TableSessionService svc, CancellationToken ct) =>
        {
            await svc.CompleteAndResetAsync(id, user.UserId(), ct);
            return Results.NoContent();
        });

        floor.MapPost("/tables/{id:guid}/abandon", async (Guid id, ClaimsPrincipal user, TableSessionService svc, CancellationToken ct) =>
        {
            await svc.AbandonSessionAsync(id, user.UserId(), ct);
            return Results.NoContent();
        });
    }
}
