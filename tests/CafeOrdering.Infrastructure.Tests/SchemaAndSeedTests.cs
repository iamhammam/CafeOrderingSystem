using CafeOrdering.Domain.Enums;
using CafeOrdering.Domain.Tables;
using CafeOrdering.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CafeOrdering.Infrastructure.Tests;

public class SchemaAndSeedTests
{
    [Fact]
    public async Task Schema_builds_and_seed_creates_realistic_demo_data_without_audit_noise()
    {
        using var env = await Env.CreateAsync();
        await using var db = env.Db();

        Assert.Equal(5, await db.Users.CountAsync());
        Assert.Equal(1, await db.Users.CountAsync(u => u.Role == UserRole.Manager));
        Assert.Equal(2, await db.Users.CountAsync(u => u.Role == UserRole.Staff));
        Assert.Equal(2, await db.Users.CountAsync(u => u.Role == UserRole.Barista));

        var tables = await db.Tables.ToListAsync();
        Assert.Equal(12, tables.Count);
        Assert.Equal(12, tables.Select(t => t.TableCode).Distinct().Count());
        Assert.All(tables, t =>
        {
            Assert.Equal(TableStatus.Available, t.Status);
            Assert.NotNull(t.AssignedStaffId);
            Assert.Equal(6, t.CurrentSessionSecret.Length);
        });
        Assert.Equal(new[] { "Main Hall", "Terrace" }, tables.Select(t => t.Zone).Distinct().OrderBy(z => z).ToArray());

        Assert.True(await db.MenuItems.CountAsync() >= 20);
        Assert.Empty(await db.AuditLogs.ToListAsync());
        Assert.Empty(env.Dispatcher.Events);
    }

    [Fact]
    public async Task Seeding_twice_changes_nothing()
    {
        using var env = await Env.CreateAsync();
        await using var db = env.Db();

        var again = await DbInitializer.SeedDemoDataAsync(db, env.Tokens, env.Clock);

        Assert.Null(again);
        Assert.Equal(12, await db.Tables.CountAsync());
    }

    [Fact]
    public async Task Money_is_stored_as_exact_integer_fils_and_round_trips()
    {
        using var env = await Env.CreateAsync();
        await using var db = env.Db();

        var raw = await db.Database
            .SqlQueryRaw<long>("SELECT \"Price\" AS \"Value\" FROM \"MenuItems\" WHERE \"Name\" = 'Espresso'")
            .SingleAsync();
        var latte = await db.MenuItems.SingleAsync(m => m.Name == "Latte");

        Assert.Equal(1500L, raw);
        Assert.Equal(2.750m, latte.Price);
    }

    [Fact]
    public async Task Required_indexes_exist_including_the_one_live_session_per_table_guard()
    {
        using var env = await Env.CreateAsync();
        await using var db = env.Db();

        var indexes = await db.Database
            .SqlQueryRaw<string>("SELECT name AS \"Value\" FROM sqlite_master WHERE type = 'index'")
            .ToListAsync();

        foreach (var expected in new[]
        {
            "UX_TableSessions_LiveSessionPerTable", "IX_TableSessions_SessionToken", "IX_TableSessions_TableId_StartedAt",
            "IX_Orders_CreatedAt", "IX_Orders_Status", "IX_Orders_ServedByStaffId", "IX_Orders_SessionId",
            "IX_Invoices_SessionId", "IX_Invoices_PaymentStatus", "IX_AuditLogs_CreatedAt"
        })
        {
            Assert.Contains(expected, indexes);
        }
    }

    [Fact]
    public async Task Table_numbers_and_codes_are_unique()
    {
        using var env = await Env.CreateAsync();
        await using (var db = env.Db())
        {
            db.Tables.Add(Table.Create(env.Tokens.NewTableCode(), 1, "Hall", env.Tokens.NewJoinPin())); // number 1 exists
            await Assert.ThrowsAnyAsync<DbUpdateException>(() => db.SaveChangesAsync());
        }

        var existing = await env.TableCodeAsync(1);
        await using (var db = env.Db())
        {
            db.Tables.Add(Table.Create(existing, 99, "Hall", env.Tokens.NewJoinPin())); // code exists
            await Assert.ThrowsAnyAsync<DbUpdateException>(() => db.SaveChangesAsync());
        }
    }
}
