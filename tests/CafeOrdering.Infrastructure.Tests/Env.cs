using CafeOrdering.Application.Abstractions;
using CafeOrdering.Application.Pricing;
using CafeOrdering.Application.Security;
using CafeOrdering.Application.Sessions;
using CafeOrdering.Domain.Enums;
using CafeOrdering.Domain.Events;
using CafeOrdering.Infrastructure.Payments;
using CafeOrdering.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace CafeOrdering.Infrastructure.Tests;

internal sealed class RecordingDispatcher : IDomainEventDispatcher
{
    public List<IDomainEvent> Events { get; } = new();

    public Task DispatchAsync(IReadOnlyCollection<IDomainEvent> events, CancellationToken ct = default)
    {
        Events.AddRange(events);
        return Task.CompletedTask;
    }
}

internal sealed class FixedTimeProvider : TimeProvider
{
    private DateTimeOffset _now;

    public FixedTimeProvider(DateTimeOffset now) => _now = now;

    public override DateTimeOffset GetUtcNow() => _now;

    public void Advance(TimeSpan by) => _now += by;
}

/// <summary>One isolated in-memory SQLite database (real SQL, real indexes) + wired services per test.</summary>
internal sealed class Env : IDisposable
{
    public const string Secret = "unit-test-webhook-secret-0123456789-abcdef";

    private readonly SqliteConnection _connection;

    public RecordingDispatcher Dispatcher { get; } = new();
    public FixedTimeProvider Clock { get; } = new(new DateTimeOffset(2026, 12, 7, 10, 0, 0, TimeSpan.Zero));
    public SecureTokenGenerator Tokens { get; } = new();
    public PricingEngine Pricing { get; } = new(new PricingOptions());
    public FakeVisaGateway Gateway { get; }

    private Env()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();
        Gateway = new FakeVisaGateway(new FakeVisaGatewayOptions { WebhookSecret = Secret }, Clock);
    }

    public static async Task<Env> CreateAsync(bool seed = true)
    {
        var env = new Env();
        await using var db = env.Db();
        await DbInitializer.MigrateAsync(db);
        if (seed) await DbInitializer.SeedDemoDataAsync(db, env.Tokens, env.Clock);
        return env;
    }

    public CafeDbContext Db() =>
        new CafeDbContext(new DbContextOptionsBuilder<CafeDbContext>().UseSqlite(_connection).Options, Dispatcher);

    public TableSessionService Sessions(CafeDbContext db) =>
        new TableSessionService(new TableRepository(db), new MenuRepository(db), new UserRepository(db), db, Tokens, Pricing, Clock);

    public VisaPaymentService Visa(CafeDbContext db) =>
        new VisaPaymentService(db, new TableRepository(db), Gateway, Clock);

    public async Task<string> TableCodeAsync(int number)
    {
        await using var db = Db();
        return await db.Tables.Where(t => t.TableNumber == number).Select(t => t.TableCode).SingleAsync();
    }

    public async Task<Guid> TableIdAsync(int number)
    {
        await using var db = Db();
        return await db.Tables.Where(t => t.TableNumber == number).Select(t => t.Id).SingleAsync();
    }

    public async Task<Guid> UserIdAsync(UserRole role)
    {
        await using var db = Db();
        return await db.Users.Where(u => u.Role == role).Select(u => u.Id).FirstAsync();
    }

    public async Task<Guid> UserIdByNameAsync(string namePrefix)
    {
        await using var db = Db();
        return await db.Users.Where(u => u.Name.StartsWith(namePrefix)).Select(u => u.Id).SingleAsync();
    }

    public async Task<Guid> MenuIdAsync(string name)
    {
        await using var db = Db();
        return await db.MenuItems.Where(m => m.Name == name).Select(m => m.Id).SingleAsync();
    }

    /// <summary>Barista prepares and staff serves every pending order of the table's live session.</summary>
    public async Task ServeAllOrdersAsync(Guid tableId)
    {
        await using var db = Db();
        var table = await new TableRepository(db).GetByIdAsync(tableId) ?? throw new InvalidOperationException("table");
        var barista = await db.Users.FirstAsync(u => u.Role == UserRole.Barista);
        var staff = await db.Users.FirstAsync(u => u.Role == UserRole.Staff);
        foreach (var order in table.CurrentSession!.Orders.Where(o => o.Status == OrderStatus.Pending).ToList())
        {
            order.StartPreparing(barista, Clock.GetUtcNow());
            order.MarkReady(barista, Clock.GetUtcNow());
            order.MarkServed(staff, Clock.GetUtcNow());
        }
        await db.SaveChangesAsync();
    }

    public void Dispose() => _connection.Dispose();
}
