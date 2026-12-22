using CafeOrdering.Application.Common;
using CafeOrdering.Application.Orders;
using CafeOrdering.Application.Sessions;
using CafeOrdering.Domain.Common;
using CafeOrdering.Domain.Enums;
using CafeOrdering.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CafeOrdering.Infrastructure.Tests;

public class OrderWorkflowTests
{
    private static OrderWorkflowService Workflow(Env env, CafeDbContext db) =>
        new OrderWorkflowService(new TableRepository(db), new UserRepository(db), db, env.Clock);

    private static async Task<(string Token, Guid TableId, Guid OrderId)> OrderAsync(Env env, int tableNumber)
    {
        var code = await env.TableCodeAsync(tableNumber);
        var tableId = await env.TableIdAsync(tableNumber);
        ScanResult scan;
        await using (var db = env.Db()) scan = await env.Sessions(db).ScanAsync(code, null);
        Guid orderId;
        await using (var db = env.Db())
            orderId = await env.Sessions(db).PlaceOrderAsync(scan.SessionToken, new[] { new OrderRequestLine(await env.MenuIdAsync("Latte"), 1) });
        return (scan.SessionToken, tableId, orderId);
    }

    [Fact]
    public async Task Barista_prepares_and_staff_serves_through_the_service()
    {
        using var env = await Env.CreateAsync();
        var (_, _, orderId) = await OrderAsync(env, 1);
        var barista = await env.UserIdAsync(UserRole.Barista);
        var staff = await env.UserIdAsync(UserRole.Staff);

        await using (var db = env.Db()) await Workflow(env, db).StartPreparingAsync(orderId, barista);
        await using (var db = env.Db()) await Workflow(env, db).MarkReadyAsync(orderId, barista);
        await using (var db = env.Db()) await Workflow(env, db).MarkServedAsync(orderId, staff);

        await using var check = env.Db();
        var order = await check.Orders.SingleAsync(o => o.Id == orderId);
        Assert.Equal(OrderStatus.Served, order.Status);
        Assert.Equal(barista, order.PreparedByBaristaId);
        Assert.Equal(staff, order.ServedByStaffId);
        Assert.NotNull(order.ReadyAt);
    }

    [Fact]
    public async Task Roles_are_enforced_and_unknown_ids_are_not_found()
    {
        using var env = await Env.CreateAsync();
        var (_, _, orderId) = await OrderAsync(env, 1);
        var barista = await env.UserIdAsync(UserRole.Barista);
        var staff = await env.UserIdAsync(UserRole.Staff);

        await using var db = env.Db();
        var wf = Workflow(env, db);
        var ex = await Assert.ThrowsAsync<DomainException>(() => wf.StartPreparingAsync(orderId, staff));
        Assert.Equal(DomainErrors.Forbidden, ex.Code);
        await Assert.ThrowsAsync<NotFoundException>(() => wf.StartPreparingAsync(Guid.NewGuid(), barista));
        await Assert.ThrowsAsync<NotFoundException>(() => wf.StartPreparingAsync(orderId, Guid.NewGuid()));
    }

    [Fact]
    public async Task Cancelling_an_order_needs_a_reason_and_is_audited()
    {
        using var env = await Env.CreateAsync();
        var (_, _, orderId) = await OrderAsync(env, 1);
        var staff = await env.UserIdAsync(UserRole.Staff);

        await using (var db = env.Db())
        {
            var ex = await Assert.ThrowsAsync<DomainException>(() => Workflow(env, db).CancelOrderAsync(orderId, staff, "  "));
            Assert.Equal(DomainErrors.Validation, ex.Code);
        }
        await using (var db = env.Db()) await Workflow(env, db).CancelOrderAsync(orderId, staff, "Out of milk");

        await using var check = env.Db();
        Assert.Equal(OrderStatus.Cancelled, (await check.Orders.SingleAsync()).Status);
        var log = await check.AuditLogs.SingleAsync(a => a.Action == "Order.Cancel");
        Assert.Equal(staff, log.ActorId);
        Assert.Contains("Out of milk", log.Details);
    }

    [Fact]
    public async Task Service_requests_are_acknowledged_and_resolved_by_staff_only()
    {
        using var env = await Env.CreateAsync();
        var (token, _, _) = await OrderAsync(env, 2);
        var barista = await env.UserIdAsync(UserRole.Barista);
        var staff = await env.UserIdAsync(UserRole.Staff);
        Guid requestId;
        await using (var db = env.Db())
            requestId = await env.Sessions(db).RequestServiceAsync(token, ServiceRequestType.Water, null);

        await using (var db = env.Db())
        {
            var ex = await Assert.ThrowsAsync<DomainException>(() => Workflow(env, db).AcknowledgeServiceRequestAsync(requestId, barista));
            Assert.Equal(DomainErrors.Forbidden, ex.Code);
        }
        await using (var db = env.Db()) await Workflow(env, db).AcknowledgeServiceRequestAsync(requestId, staff);
        await using (var db = env.Db()) await Workflow(env, db).ResolveServiceRequestAsync(requestId, staff);

        await using var check = env.Db();
        var request = await check.ServiceRequests.SingleAsync();
        Assert.Equal(ServiceRequestStatus.Resolved, request.Status);
        Assert.Equal(staff, request.HandledByStaffId);
    }

    [Fact]
    public async Task Rejecting_cliq_and_cancelling_a_card_attempt_work_through_the_service()
    {
        using var env = await Env.CreateAsync();
        var (token, tableId, _) = await OrderAsync(env, 3);
        var staff = await env.UserIdAsync(UserRole.Staff);
        await using (var db = env.Db()) await env.Sessions(db).RequestBillAsync(token);
        await using (var db = env.Db()) await env.Sessions(db).ChoosePaymentMethodAsync(token, PaymentMethod.CliQ);

        await using (var db = env.Db()) await Workflow(env, db).RejectCliQAsync(tableId, staff, "Transfer not received");

        await using (var db = env.Db())
        {
            var invoice = await db.Invoices.SingleAsync();
            Assert.Equal(PaymentStatus.Failed, invoice.PaymentStatus);
            Assert.Equal("Transfer not received", invoice.FailureReason);
            Assert.Contains(await db.AuditLogs.Select(a => a.Action).ToListAsync(), a => a == "Payment.Reject");
        }

        await using (var db = env.Db())
        {
            await Assert.ThrowsAsync<DomainException>(() => Workflow(env, db).CancelVisaAttemptAsync(tableId, staff)); // no card attempt exists
        }
    }
}
