using CafeOrdering.Infrastructure.Persistence;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using CafeOrdering.Domain.Enums;

namespace CafeOrdering.Api.Hubs;

public static class HubGroups
{
    public const string Kitchen = "kitchen";
    public const string Floor = "floor";
    public const string Managers = "managers";
    public static string Staff(Guid userId) => $"staff:{userId}";
    public static string Session(Guid sessionId) => $"session:{sessionId}";
}

/// <summary>Event names the clients subscribe to (camelCase, stable contract for the React apps).</summary>
public static class HubEvents
{
    public const string OrderPlaced = "orderPlaced";
    public const string OrderUpdated = "orderUpdated";
    public const string OrderReady = "orderReady";
    public const string OrderServed = "orderServed";
    public const string ServiceRequested = "serviceRequested";
    public const string ServiceRequestUpdated = "serviceRequestUpdated";
    public const string BillRequested = "billRequested";
    public const string BillReopened = "billReopened";
    public const string CashPaymentRequested = "cashPaymentRequested";
    public const string CliqAwaitingVerification = "cliqAwaitingVerification";
    public const string TablePaid = "tablePaid";
    public const string PaymentFailed = "paymentFailed";
    public const string InvoiceUpdated = "invoiceUpdated";
    public const string TableStatusChanged = "tableStatusChanged";
    public const string SessionStarted = "sessionStarted";
    public const string TableReset = "tableReset";
    public const string SessionEnded = "sessionEnded";
}

/// <summary>
/// Push channel only: clients never call hub methods, every action goes through the REST API (so every action is
/// authorised, validated, audited and rate-limited in one place).
/// Staff connect with their JWT (?access_token=...); guests connect with ?sessionToken=... and only receive their own table's events.
/// </summary>
public sealed class CafeHub : Hub
{
    private readonly CafeDbContext _db;

    public CafeHub(CafeDbContext db) => _db = db;

    public override async Task OnConnectedAsync()
    {
        var user = Context.User;
        if (user?.Identity?.IsAuthenticated == true)
        {
            var role = user.FindFirst("role")?.Value;
            var id = user.FindFirst("sub")?.Value;
            if (!Guid.TryParse(id, out var userId) || !Enum.TryParse<UserRole>(role, out var parsedRole))
            {
                Context.Abort();
                return;
            }

            await Groups.AddToGroupAsync(Context.ConnectionId, HubGroups.Staff(userId));
            await Groups.AddToGroupAsync(Context.ConnectionId, HubGroups.Kitchen);
            if (parsedRole is UserRole.Staff or UserRole.Manager)
                await Groups.AddToGroupAsync(Context.ConnectionId, HubGroups.Floor);
            if (parsedRole == UserRole.Manager)
                await Groups.AddToGroupAsync(Context.ConnectionId, HubGroups.Managers);
        }
        else
        {
            var token = Context.GetHttpContext()?.Request.Query["sessionToken"].ToString();
            Guid? sessionId = null;
            if (!string.IsNullOrEmpty(token) && token.Length <= 128)
            {
                sessionId = await _db.TableSessions
                    .Where(s => s.SessionToken == token && s.Status != SessionStatus.Expired)
                    .Select(s => (Guid?)s.Id)
                    .FirstOrDefaultAsync();
            }

            if (sessionId is null)
            {
                Context.Abort(); // unknown / expired session: no anonymous listeners
                return;
            }
            await Groups.AddToGroupAsync(Context.ConnectionId, HubGroups.Session(sessionId.Value));
        }

        await base.OnConnectedAsync();
    }
}
