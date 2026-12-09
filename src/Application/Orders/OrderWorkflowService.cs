using CafeOrdering.Application.Abstractions;
using CafeOrdering.Application.Common;
using CafeOrdering.Domain.Ordering;
using CafeOrdering.Domain.Service;
using CafeOrdering.Domain.Users;

namespace CafeOrdering.Application.Orders;

/// <summary>Kitchen / floor / cashier actions on existing orders, service requests and invoices. The domain enforces roles and states.</summary>
public sealed class OrderWorkflowService
{
    private readonly ITableRepository _tables;
    private readonly IUserRepository _users;
    private readonly IUnitOfWork _uow;
    private readonly TimeProvider _clock;

    public OrderWorkflowService(ITableRepository tables, IUserRepository users, IUnitOfWork uow, TimeProvider clock)
    {
        _tables = tables;
        _users = users;
        _uow = uow;
        _clock = clock;
    }

    public async Task StartPreparingAsync(Guid orderId, Guid actorId, CancellationToken ct = default)
    {
        var (order, actor) = await LoadOrderAsync(orderId, actorId, ct);
        order.StartPreparing(actor, _clock.GetUtcNow());
        await _uow.SaveChangesAsync(ct);
    }

    public async Task MarkReadyAsync(Guid orderId, Guid actorId, CancellationToken ct = default)
    {
        var (order, actor) = await LoadOrderAsync(orderId, actorId, ct);
        order.MarkReady(actor, _clock.GetUtcNow());
        await _uow.SaveChangesAsync(ct);
    }

    public async Task MarkServedAsync(Guid orderId, Guid actorId, CancellationToken ct = default)
    {
        var (order, actor) = await LoadOrderAsync(orderId, actorId, ct);
        order.MarkServed(actor, _clock.GetUtcNow());
        await _uow.SaveChangesAsync(ct);
    }

    public async Task CancelOrderAsync(Guid orderId, Guid actorId, string reason, CancellationToken ct = default)
    {
        var (order, actor) = await LoadOrderAsync(orderId, actorId, ct);
        order.Cancel(actor, reason, _clock.GetUtcNow());
        await _uow.SaveChangesAsync(ct);
    }

    public async Task CancelItemAsync(Guid orderId, Guid itemId, Guid actorId, string reason, CancellationToken ct = default)
    {
        var (order, actor) = await LoadOrderAsync(orderId, actorId, ct);
        order.CancelItem(actor, itemId, reason, _clock.GetUtcNow());
        await _uow.SaveChangesAsync(ct);
    }

    public async Task AcknowledgeServiceRequestAsync(Guid requestId, Guid actorId, CancellationToken ct = default)
    {
        var (request, actor) = await LoadRequestAsync(requestId, actorId, ct);
        request.Acknowledge(actor, _clock.GetUtcNow());
        await _uow.SaveChangesAsync(ct);
    }

    public async Task ResolveServiceRequestAsync(Guid requestId, Guid actorId, CancellationToken ct = default)
    {
        var (request, actor) = await LoadRequestAsync(requestId, actorId, ct);
        request.Resolve(actor, _clock.GetUtcNow());
        await _uow.SaveChangesAsync(ct);
    }

    public async Task RejectCliQAsync(Guid tableId, Guid actorId, string reason, CancellationToken ct = default)
    {
        var table = await _tables.GetByIdAsync(tableId, ct) ?? throw new NotFoundException("Table not found.");
        var actor = await RequireUserAsync(actorId, ct);
        table.RejectCliQPayment(actor, reason, _clock.GetUtcNow());
        await _uow.SaveChangesAsync(ct);
    }

    public async Task CancelVisaAttemptAsync(Guid tableId, Guid actorId, CancellationToken ct = default)
    {
        var table = await _tables.GetByIdAsync(tableId, ct) ?? throw new NotFoundException("Table not found.");
        var actor = await RequireUserAsync(actorId, ct);
        table.CancelVisaAttempt(actor);
        await _uow.SaveChangesAsync(ct);
    }

    private async Task<(Order Order, User Actor)> LoadOrderAsync(Guid orderId, Guid actorId, CancellationToken ct)
    {
        var table = await _tables.GetByOrderIdAsync(orderId, ct) ?? throw new NotFoundException("Order not found.");
        var order = table.CurrentSession?.Orders.FirstOrDefault(o => o.Id == orderId)
                    ?? throw new NotFoundException("Order not found (its session has ended).");
        return (order, await RequireUserAsync(actorId, ct));
    }

    private async Task<(ServiceRequest Request, User Actor)> LoadRequestAsync(Guid requestId, Guid actorId, CancellationToken ct)
    {
        var table = await _tables.GetByServiceRequestIdAsync(requestId, ct) ?? throw new NotFoundException("Request not found.");
        var request = table.CurrentSession?.ServiceRequests.FirstOrDefault(r => r.Id == requestId)
                      ?? throw new NotFoundException("Request not found (its session has ended).");
        return (request, await RequireUserAsync(actorId, ct));
    }

    private async Task<User> RequireUserAsync(Guid id, CancellationToken ct) =>
        await _users.GetByIdAsync(id, ct) ?? throw new NotFoundException("User not found.");
}
