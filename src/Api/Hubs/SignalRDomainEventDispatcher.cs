using CafeOrdering.Application.Abstractions;
using CafeOrdering.Domain.Enums;
using CafeOrdering.Domain.Events;
using CafeOrdering.Infrastructure.Persistence;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace CafeOrdering.Api.Hubs;

/// <summary>
/// Turns committed domain events into real-time messages (no polling anywhere).
/// Routing: kitchen screen gets new/changed orders; the assigned staff member (or the whole floor when nobody is
/// assigned) gets "order ready" and service requests; the floor/cashier gets bill, cash, CliQ and "paid via Visa" alerts;
/// the guest only gets events of their own session. A failure here never rolls back or fails the business operation.
/// </summary>
public sealed class SignalRDomainEventDispatcher : IDomainEventDispatcher
{
    private sealed record TableInfo(Guid Id, int Number, string Zone, Guid? AssignedStaffId);

    private readonly IHubContext<CafeHub> _hub;
    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<SignalRDomainEventDispatcher> _logger;

    public SignalRDomainEventDispatcher(IHubContext<CafeHub> hub, IServiceScopeFactory scopes, ILogger<SignalRDomainEventDispatcher> logger)
    {
        _hub = hub;
        _scopes = scopes;
        _logger = logger;
    }

    public async Task DispatchAsync(IReadOnlyCollection<IDomainEvent> events, CancellationToken ct = default)
    {
        try
        {
            var tableIds = events.Select(TableIdOf).Where(id => id.HasValue).Select(id => id!.Value).Distinct().ToList();
            var tables = await LoadTablesAsync(tableIds, ct);
            foreach (var domainEvent in events)
                await PublishAsync(domainEvent, tables, ct);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Real-time dispatch failed; the committed change is unaffected.");
        }
    }

    private async Task<Dictionary<Guid, TableInfo>> LoadTablesAsync(List<Guid> ids, CancellationToken ct)
    {
        if (ids.Count == 0) return new Dictionary<Guid, TableInfo>();
        using var scope = _scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CafeDbContext>();
        return await db.Tables.AsNoTracking()
            .Where(t => ids.Contains(t.Id))
            .Select(t => new TableInfo(t.Id, t.TableNumber, t.Zone, t.AssignedStaffId))
            .ToDictionaryAsync(t => t.Id, ct);
    }

    private static Guid? TableIdOf(IDomainEvent e) => e switch
    {
        TableStatusChanged x => x.TableId,
        SessionStarted x => x.TableId,
        TableReset x => x.TableId,
        OrderPlaced x => x.TableId,
        OrderStatusChanged x => x.TableId,
        OrderItemCancelled x => x.TableId,
        ServiceRequested x => x.TableId,
        ServiceRequestStatusChanged x => x.TableId,
        BillRequested x => x.TableId,
        BillReopened x => x.TableId,
        PaymentMethodChosen x => x.TableId,
        PaymentStatusChanged x => x.TableId,
        _ => null
    };

    /// <summary>The assigned staff member of the table, or every floor member when none is assigned.</summary>
    private static string[] StaffTargets(TableInfo? table) =>
        table?.AssignedStaffId is { } id ? new[] { HubGroups.Staff(id), HubGroups.Managers } : new[] { HubGroups.Floor };

    private Task Send(IEnumerable<string> groups, string method, object payload, CancellationToken ct) =>
        _hub.Clients.Groups(groups.Distinct().ToList()).SendAsync(method, payload, ct);

    private async Task PublishAsync(IDomainEvent domainEvent, Dictionary<Guid, TableInfo> tables, CancellationToken ct)
    {
        TableInfo? Table(Guid id) => tables.TryGetValue(id, out var t) ? t : null;

        switch (domainEvent)
        {
            case SessionStarted e:
            {
                var t = Table(e.TableId);
                await Send(new[] { HubGroups.Floor }, HubEvents.SessionStarted, new { tableId = e.TableId, tableNumber = t?.Number, zone = t?.Zone, at = e.OccurredAt }, ct);
                break;
            }
            case TableStatusChanged e:
            {
                var t = Table(e.TableId);
                await Send(new[] { HubGroups.Floor, HubGroups.Managers }, HubEvents.TableStatusChanged,
                    new { tableId = e.TableId, tableNumber = t?.Number, from = e.From.ToString(), status = e.To.ToString(), at = e.OccurredAt }, ct);
                break;
            }
            case OrderPlaced e:
            {
                var t = Table(e.TableId);
                await Send(new[] { HubGroups.Kitchen }, HubEvents.OrderPlaced,
                    new { orderId = e.OrderId, tableId = e.TableId, tableNumber = t?.Number, zone = t?.Zone, at = e.OccurredAt }, ct);
                await Send(new[] { HubGroups.Session(e.SessionId) }, HubEvents.OrderUpdated, new { orderId = e.OrderId, status = OrderStatus.Pending.ToString() }, ct);
                break;
            }
            case OrderStatusChanged e:
            {
                var t = Table(e.TableId);
                var status = e.To.ToString();
                await Send(new[] { HubGroups.Session(e.SessionId) }, HubEvents.OrderUpdated, new { orderId = e.OrderId, status }, ct);
                await Send(new[] { HubGroups.Kitchen }, HubEvents.OrderUpdated, new { orderId = e.OrderId, tableNumber = t?.Number, status }, ct);
                if (e.To == OrderStatus.Ready)
                    await Send(StaffTargets(t), HubEvents.OrderReady, new { orderId = e.OrderId, tableId = e.TableId, tableNumber = t?.Number, zone = t?.Zone, at = e.OccurredAt }, ct);
                if (e.To == OrderStatus.Served)
                    await Send(new[] { HubGroups.Managers, HubGroups.Kitchen }, HubEvents.OrderServed,
                        new { orderId = e.OrderId, tableNumber = t?.Number, servedByUserId = e.ActorId, at = e.OccurredAt }, ct);
                break;
            }
            case OrderItemCancelled e:
            {
                var t = Table(e.TableId);
                await Send(new[] { HubGroups.Kitchen, HubGroups.Session(e.SessionId) }, HubEvents.OrderUpdated,
                    new { orderId = e.OrderId, tableNumber = t?.Number, itemCancelled = e.OrderItemId }, ct);
                break;
            }
            case ServiceRequested e:
            {
                var t = Table(e.TableId);
                await Send(StaffTargets(t), HubEvents.ServiceRequested,
                    new { requestId = e.ServiceRequestId, type = e.Type.ToString(), tableId = e.TableId, tableNumber = t?.Number, zone = t?.Zone, at = e.OccurredAt }, ct);
                break;
            }
            case ServiceRequestStatusChanged e:
            {
                var t = Table(e.TableId);
                var payload = new { requestId = e.ServiceRequestId, tableNumber = t?.Number, status = e.To.ToString() };
                await Send(new[] { HubGroups.Floor, HubGroups.Session(e.SessionId) }, HubEvents.ServiceRequestUpdated, payload, ct);
                break;
            }
            case BillRequested e:
            {
                var t = Table(e.TableId);
                await Send(new[] { HubGroups.Floor }, HubEvents.BillRequested, new { tableId = e.TableId, tableNumber = t?.Number, total = e.TotalAmount, at = e.OccurredAt }, ct);
                await Send(new[] { HubGroups.Session(e.SessionId) }, HubEvents.InvoiceUpdated, new { status = PaymentStatus.Unpaid.ToString() }, ct);
                break;
            }
            case BillReopened e:
            {
                var t = Table(e.TableId);
                await Send(new[] { HubGroups.Floor }, HubEvents.BillReopened, new { tableId = e.TableId, tableNumber = t?.Number }, ct);
                await Send(new[] { HubGroups.Session(e.SessionId) }, HubEvents.InvoiceUpdated, new { status = PaymentStatus.Unpaid.ToString() }, ct);
                break;
            }
            case PaymentMethodChosen e:
            {
                var t = Table(e.TableId);
                var payload = new { tableId = e.TableId, tableNumber = t?.Number, amount = e.TotalAmount, method = e.Method.ToString() };
                if (e.Method == PaymentMethod.Cash)
                    await Send(StaffTargets(t).Append(HubGroups.Floor), HubEvents.CashPaymentRequested, payload, ct);
                else if (e.Method == PaymentMethod.CliQ)
                    await Send(new[] { HubGroups.Floor }, HubEvents.CliqAwaitingVerification, payload, ct);
                await Send(new[] { HubGroups.Session(e.SessionId) }, HubEvents.InvoiceUpdated, new { method = e.Method.ToString() }, ct);
                break;
            }
            case PaymentStatusChanged e:
            {
                var t = Table(e.TableId);
                await Send(new[] { HubGroups.Session(e.SessionId) }, HubEvents.InvoiceUpdated, new { status = e.To.ToString(), method = e.Method?.ToString() }, ct);
                if (e.To == PaymentStatus.Paid)
                {
                    var via = e.Method?.ToString() ?? "Unknown";
                    await Send(new[] { HubGroups.Floor, HubGroups.Managers }, HubEvents.TablePaid, new
                    {
                        tableId = e.TableId, tableNumber = t?.Number, method = via, amount = e.TotalAmount, at = e.OccurredAt,
                        message = e.Method == PaymentMethod.Visa
                            ? $"Table {t?.Number} paid via Visa - ready for reset."
                            : $"Table {t?.Number} payment confirmed ({via}) - ready for reset."
                    }, ct);
                }
                else if (e.To == PaymentStatus.Failed)
                {
                    await Send(new[] { HubGroups.Floor }, HubEvents.PaymentFailed,
                        new { tableId = e.TableId, tableNumber = t?.Number, method = e.Method?.ToString(), reason = e.Detail }, ct);
                }
                break;
            }
            case TableReset e:
            {
                var t = Table(e.TableId);
                await Send(new[] { HubGroups.Session(e.SessionId) }, HubEvents.SessionEnded, new { reason = e.Reason.ToString() }, ct);
                await Send(new[] { HubGroups.Floor, HubGroups.Managers }, HubEvents.TableReset, new { tableId = e.TableId, tableNumber = t?.Number }, ct);
                break;
            }
        }
    }
}
