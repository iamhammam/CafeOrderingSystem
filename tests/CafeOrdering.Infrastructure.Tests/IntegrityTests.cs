using CafeOrdering.Application.Sessions;
using CafeOrdering.Domain.Audit;
using CafeOrdering.Domain.Enums;
using CafeOrdering.Domain.Events;
using CafeOrdering.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CafeOrdering.Infrastructure.Tests;

public class IntegrityTests
{
    [Fact]
    public async Task Two_simultaneous_scans_can_never_create_two_live_sessions()
    {
        using var env = await Env.CreateAsync();
        var id = await env.TableIdAsync(6);
        await using var dbA = env.Db();
        await using var dbB = env.Db();
        var tableA = await new TableRepository(dbA).GetByIdAsync(id);
        var tableB = await new TableRepository(dbB).GetByIdAsync(id);

        tableA!.StartSession(env.Tokens.NewSessionToken(), env.Clock.GetUtcNow());
        tableB!.StartSession(env.Tokens.NewSessionToken(), env.Clock.GetUtcNow());
        await dbA.SaveChangesAsync();

        await Assert.ThrowsAnyAsync<DbUpdateException>(() => dbB.SaveChangesAsync());

        await using var check = env.Db();
        Assert.Equal(1, await check.TableSessions.CountAsync(s => s.Status != SessionStatus.Expired));
    }

    [Fact]
    public async Task The_same_session_token_cannot_exist_twice()
    {
        using var env = await Env.CreateAsync();
        await using var db = env.Db();
        var repo = new TableRepository(db);
        var t7 = await repo.GetByIdAsync(await env.TableIdAsync(7));
        var t8 = await repo.GetByIdAsync(await env.TableIdAsync(8));
        var token = env.Tokens.NewSessionToken();

        t7!.StartSession(token, env.Clock.GetUtcNow());
        t8!.StartSession(token, env.Clock.GetUtcNow());

        await Assert.ThrowsAnyAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public async Task Two_cashiers_cannot_both_settle_the_same_invoice_and_the_loser_leaves_no_audit_trace()
    {
        using var env = await Env.CreateAsync();
        var code = await env.TableCodeAsync(9);
        var tableId = await env.TableIdAsync(9);
        ScanResult scan;
        await using (var db = env.Db()) scan = await env.Sessions(db).ScanAsync(code, null);
        await using (var db = env.Db())
            await env.Sessions(db).PlaceOrderAsync(scan.SessionToken, new[] { new OrderRequestLine(await env.MenuIdAsync("Latte"), 1) });
        await using (var db = env.Db()) await env.Sessions(db).RequestBillAsync(scan.SessionToken);
        await using (var db = env.Db()) await env.Sessions(db).ChoosePaymentMethodAsync(scan.SessionToken, PaymentMethod.Cash);

        await using var dbA = env.Db();
        await using var dbB = env.Db();
        var tableA = await new TableRepository(dbA).GetByIdAsync(tableId);
        var tableB = await new TableRepository(dbB).GetByIdAsync(tableId);
        var staffA = await dbA.Users.FirstAsync(u => u.Role == UserRole.Staff);
        var staffB = await dbB.Users.FirstAsync(u => u.Role == UserRole.Staff);

        tableA!.ConfirmCashPayment(staffA, env.Clock.GetUtcNow());
        tableB!.ConfirmCashPayment(staffB, env.Clock.GetUtcNow());
        await dbA.SaveChangesAsync();

        await Assert.ThrowsAnyAsync<DbUpdateException>(() => dbB.SaveChangesAsync());

        await using var check = env.Db();
        Assert.Equal(1, await check.AuditLogs.CountAsync(a => a.Action == AuditActions.PaymentConfirm));
        Assert.Single(env.Dispatcher.Events.OfType<PaymentStatusChanged>(), e => e.To == PaymentStatus.Paid);
    }

    [Fact]
    public async Task Domain_events_are_cleared_after_a_successful_save_so_they_are_never_dispatched_twice()
    {
        using var env = await Env.CreateAsync();
        var id = await env.TableIdAsync(1);
        await using var db = env.Db();
        var table = await new TableRepository(db).GetByIdAsync(id);

        table!.StartSession(env.Tokens.NewSessionToken(), env.Clock.GetUtcNow());
        Assert.NotEmpty(table.DomainEvents);
        await db.SaveChangesAsync();

        Assert.Empty(table.DomainEvents);
        var dispatched = env.Dispatcher.Events.Count;
        await db.SaveChangesAsync(); // nothing new
        Assert.Equal(dispatched, env.Dispatcher.Events.Count);
    }

    [Fact]
    public async Task Synchronous_save_is_blocked_so_audit_and_events_cannot_be_skipped()
    {
        using var env = await Env.CreateAsync();
        await using var db = env.Db();
        Assert.Throws<NotSupportedException>(() => db.SaveChanges());
    }
}
