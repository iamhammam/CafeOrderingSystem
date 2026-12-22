using CafeOrdering.Application.Common;
using CafeOrdering.Application.Sessions;
using CafeOrdering.Domain.Audit;
using CafeOrdering.Domain.Common;
using CafeOrdering.Domain.Enums;
using CafeOrdering.Domain.Events;
using CafeOrdering.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CafeOrdering.Infrastructure.Tests;

public class PersistedFlowTests
{
    [Fact]
    public async Task Full_cycle_scan_order_serve_pay_cash_reset_with_token_rotation_audit_and_events()
    {
        using var env = await Env.CreateAsync();
        var code = await env.TableCodeAsync(3);
        var tableId = await env.TableIdAsync(3);
        var staffId = await env.UserIdAsync(UserRole.Staff);
        var latte = await env.MenuIdAsync("Latte");
        var cake = await env.MenuIdAsync("Chocolate Cake");

        // 1) guest scans the QR
        ScanResult scan;
        await using (var db = env.Db()) scan = await env.Sessions(db).ScanAsync(code, null);
        Assert.Equal(43, scan.SessionToken.Length);
        Assert.Equal(6, scan.JoinPin.Length);

        // 2) guest orders (prices come from the DB)
        await using (var db = env.Db())
        {
            await env.Sessions(db).PlaceOrderAsync(scan.SessionToken,
                new[] { new OrderRequestLine(latte, 2, "oat milk"), new OrderRequestLine(cake, 1) });
        }

        // 3) barista prepares, staff serves
        await env.ServeAllOrdersAsync(tableId);

        // 4) guest requests the bill and chooses cash
        InvoiceSummary bill;
        await using (var db = env.Db()) bill = await env.Sessions(db).RequestBillAsync(scan.SessionToken);
        Assert.Equal(8.750m, bill.SubTotal);     // 2 x 2.750 + 3.250
        Assert.Equal(0.875m, bill.ServiceFee);
        Assert.Equal(1.540m, bill.Tax);
        Assert.Equal(11.165m, bill.Total);
        await using (var db = env.Db()) await env.Sessions(db).ChoosePaymentMethodAsync(scan.SessionToken, PaymentMethod.Cash);

        // the table is still locked: only staff can settle and reset
        await using (var db = env.Db())
        {
            var ex = await Assert.ThrowsAsync<DomainException>(() => env.Sessions(db).CompleteAndResetAsync(tableId, staffId));
            Assert.Equal(DomainErrors.PaymentNotSettled, ex.Code);
        }

        // 5) staff confirms cash, then completes & resets
        await using (var db = env.Db()) await env.Sessions(db).ConfirmCashAsync(tableId, staffId);
        await using (var db = env.Db()) await env.Sessions(db).CompleteAndResetAsync(tableId, staffId);

        // 6) persisted result
        await using (var db = env.Db())
        {
            var repo = new TableRepository(db);
            Assert.Null(await repo.GetBySessionTokenAsync(scan.SessionToken)); // old token resolves to nothing, forever

            var table = await repo.GetByIdAsync(tableId);
            Assert.Equal(TableStatus.Available, table!.Status);
            Assert.Null(table.CurrentSession);
            Assert.NotEqual(scan.JoinPin, table.CurrentSessionSecret);

            var old = await db.TableSessions.SingleAsync();
            Assert.Equal(SessionStatus.Expired, old.Status);
            Assert.Equal(staffId, old.ResetByUserId);
            Assert.NotNull(old.EndedAt);
            Assert.Equal(env.Clock.GetUtcNow(), old.StartedAt); // DateTimeOffset round-trips

            var invoice = await db.Invoices.SingleAsync();
            Assert.Equal(11.165m, invoice.TotalAmount);
            Assert.Equal(PaymentStatus.Paid, invoice.PaymentStatus);
            Assert.Equal(PaymentMethod.Cash, invoice.PaymentMethod);
            Assert.Equal(staffId, invoice.ConfirmedByUserId);

            var items = await db.OrderItems.ToListAsync();
            Assert.Equal(2, items.Count);
            Assert.Contains(items, i => i.Notes == "oat milk" && i.UnitPriceSnapshot == 2.750m && i.Quantity == 2);

            var audit = await db.AuditLogs.Select(a => a.Action).ToListAsync();
            Assert.Contains(AuditActions.PaymentConfirm, audit);
            Assert.Contains(AuditActions.TableReset, audit);
        }

        // the real-time layer received the business events after commit
        Assert.Single(env.Dispatcher.Events.OfType<SessionStarted>());
        Assert.Single(env.Dispatcher.Events.OfType<OrderPlaced>());
        Assert.Contains(env.Dispatcher.Events.OfType<OrderStatusChanged>(), e => e.To == OrderStatus.Served);
        Assert.Contains(env.Dispatcher.Events.OfType<PaymentStatusChanged>(), e => e.To == PaymentStatus.Paid);
        Assert.Single(env.Dispatcher.Events.OfType<TableReset>());

        // 7) the old session can never touch the table again
        await using (var db = env.Db())
        {
            await Assert.ThrowsAsync<NotFoundException>(() =>
                env.Sessions(db).PlaceOrderAsync(scan.SessionToken, new[] { new OrderRequestLine(latte, 1) }));
        }
        await using (var db = env.Db())
        {
            await Assert.ThrowsAsync<NotFoundException>(() => env.Sessions(db).RequestBillAsync(scan.SessionToken));
        }

        // 8) the next guest gets a brand-new independent session
        ScanResult next;
        await using (var db = env.Db()) next = await env.Sessions(db).ScanAsync(code, null);
        Assert.NotEqual(scan.SessionToken, next.SessionToken);
        Assert.NotEqual(scan.JoinPin, next.JoinPin);
        await using (var db = env.Db())
        {
            Assert.Equal(2, await db.TableSessions.CountAsync());
            Assert.Empty(await db.Orders.Where(o => o.Session.Status == SessionStatus.Active).ToListAsync());
        }
    }

    [Fact]
    public async Task A_second_scan_of_an_occupied_table_is_refused()
    {
        using var env = await Env.CreateAsync();
        var code = await env.TableCodeAsync(1);
        await using (var db = env.Db()) await env.Sessions(db).ScanAsync(code, null);

        await using var db2 = env.Db();
        var ex = await Assert.ThrowsAsync<DomainException>(() => env.Sessions(db2).ScanAsync(code, null));
        Assert.Equal(DomainErrors.TableNotAvailable, ex.Code);
    }

    [Fact]
    public async Task Join_pin_returns_the_running_session_only_with_the_right_pin()
    {
        using var env = await Env.CreateAsync();
        var code = await env.TableCodeAsync(4);
        ScanResult scan;
        await using (var db = env.Db()) scan = await env.Sessions(db).ScanAsync(code, null);

        await using (var db = env.Db())
        {
            Assert.Equal(scan.SessionToken, await env.Sessions(db).JoinAsync(code, scan.JoinPin));
        }
        await using (var db = env.Db())
        {
            var wrong = scan.JoinPin == "000000" ? "111111" : "000000";
            var ex = await Assert.ThrowsAsync<DomainException>(() => env.Sessions(db).JoinAsync(code, wrong));
            Assert.Equal(DomainErrors.Forbidden, ex.Code);
        }
        await using (var db = env.Db()) // an available table cannot be "joined"
        {
            var other = await env.TableCodeAsync(5);
            await Assert.ThrowsAsync<DomainException>(() => env.Sessions(db).JoinAsync(other, "123456"));
        }
    }

    [Fact]
    public async Task Unknown_tokens_codes_and_menu_items_are_not_found()
    {
        using var env = await Env.CreateAsync();
        var code = await env.TableCodeAsync(1);
        ScanResult scan;
        await using (var db = env.Db()) scan = await env.Sessions(db).ScanAsync(code, null);

        await using var db2 = env.Db();
        await Assert.ThrowsAsync<NotFoundException>(() => env.Sessions(db2).ScanAsync("doesnotexist1", null));
        await Assert.ThrowsAsync<NotFoundException>(() => env.Sessions(db2).RequestBillAsync("not-a-real-token"));
        await Assert.ThrowsAsync<NotFoundException>(() =>
            env.Sessions(db2).PlaceOrderAsync(scan.SessionToken, new[] { new OrderRequestLine(Guid.NewGuid(), 1) }));
    }

    [Fact]
    public async Task Baristas_cannot_settle_payments_and_nothing_changes()
    {
        using var env = await Env.CreateAsync();
        var code = await env.TableCodeAsync(2);
        var tableId = await env.TableIdAsync(2);
        var barista = await env.UserIdAsync(UserRole.Barista);
        ScanResult scan;
        await using (var db = env.Db()) scan = await env.Sessions(db).ScanAsync(code, null);
        await using (var db = env.Db())
            await env.Sessions(db).PlaceOrderAsync(scan.SessionToken, new[] { new OrderRequestLine(await env.MenuIdAsync("Espresso"), 1) });
        await using (var db = env.Db()) await env.Sessions(db).RequestBillAsync(scan.SessionToken);
        await using (var db = env.Db()) await env.Sessions(db).ChoosePaymentMethodAsync(scan.SessionToken, PaymentMethod.Cash);

        await using (var db = env.Db())
        {
            var ex = await Assert.ThrowsAsync<DomainException>(() => env.Sessions(db).ConfirmCashAsync(tableId, barista));
            Assert.Equal(DomainErrors.Forbidden, ex.Code);
        }

        await using (var db = env.Db())
        {
            Assert.Equal(PaymentStatus.Unpaid, (await db.Invoices.SingleAsync()).PaymentStatus);
            Assert.Equal(TableStatus.Billing, (await db.Tables.SingleAsync(t => t.Id == tableId)).Status);
        }
    }

    [Fact]
    public async Task Visa_must_go_through_the_gateway_flow_not_the_manual_method_chooser()
    {
        using var env = await Env.CreateAsync();
        var code = await env.TableCodeAsync(1);
        ScanResult scan;
        await using (var db = env.Db()) scan = await env.Sessions(db).ScanAsync(code, null);

        await using var db2 = env.Db();
        var ex = await Assert.ThrowsAsync<DomainException>(() =>
            env.Sessions(db2).ChoosePaymentMethodAsync(scan.SessionToken, PaymentMethod.Visa));
        Assert.Equal(DomainErrors.Validation, ex.Code);
    }

    [Fact]
    public async Task Abandoning_an_empty_session_frees_the_table_and_rotates_the_pin()
    {
        using var env = await Env.CreateAsync();
        var code = await env.TableCodeAsync(6);
        var tableId = await env.TableIdAsync(6);
        var staffId = await env.UserIdAsync(UserRole.Staff);
        ScanResult scan;
        await using (var db = env.Db()) scan = await env.Sessions(db).ScanAsync(code, null);

        await using (var db = env.Db()) await env.Sessions(db).AbandonSessionAsync(tableId, staffId);

        await using (var db = env.Db())
        {
            var table = await db.Tables.SingleAsync(t => t.Id == tableId);
            Assert.Equal(TableStatus.Available, table.Status);
            Assert.NotEqual(scan.JoinPin, table.CurrentSessionSecret);
            Assert.Contains(await db.AuditLogs.Select(a => a.Action).ToListAsync(), a => a == AuditActions.TableAbandon);
        }
    }
}
