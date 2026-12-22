using CafeOrdering.Application.Abstractions;
using CafeOrdering.Domain.Enums;
using CafeOrdering.Domain.Menu;
using CafeOrdering.Domain.Tables;
using CafeOrdering.Domain.Users;
using Microsoft.EntityFrameworkCore;

namespace CafeOrdering.Infrastructure.Persistence;

public sealed class TableRepository : ITableRepository
{
    private readonly CafeDbContext _db;

    public TableRepository(CafeDbContext db) => _db = db;

    /// <summary>Table + live session graph. Expired sessions are never loaded (history is queried separately).</summary>
    private IQueryable<Table> Aggregate() => _db.Tables
        .Include(t => t.Sessions.Where(s => s.Status != SessionStatus.Expired)).ThenInclude(s => s.Invoice)
        .Include(t => t.Sessions.Where(s => s.Status != SessionStatus.Expired)).ThenInclude(s => s.ServiceRequests)
        .Include(t => t.Sessions.Where(s => s.Status != SessionStatus.Expired)).ThenInclude(s => s.Orders).ThenInclude(o => o.Items)
        .AsSplitQuery();

    public Task<Table?> GetByCodeAsync(string tableCode, CancellationToken ct = default)
    {
        var code = (tableCode ?? string.Empty).Trim().ToLowerInvariant();
        if (code.Length is < 8 or > 32) return Task.FromResult<Table?>(null);
        return Aggregate().FirstOrDefaultAsync(t => t.TableCode == code, ct);
    }

    public Task<Table?> GetByIdAsync(Guid id, CancellationToken ct = default) =>
        Aggregate().FirstOrDefaultAsync(t => t.Id == id, ct);

    public async Task<Table?> GetBySessionTokenAsync(string sessionToken, CancellationToken ct = default)
    {
        if (string.IsNullOrEmpty(sessionToken) || sessionToken.Length > 128) return null;

        var tableId = await _db.TableSessions
            .Where(s => s.SessionToken == sessionToken && s.Status != SessionStatus.Expired)
            .Select(s => (Guid?)s.TableId)
            .FirstOrDefaultAsync(ct);

        return tableId is null ? null : await GetByIdAsync(tableId.Value, ct);
    }

    public async Task<Table?> GetByOrderIdAsync(Guid orderId, CancellationToken ct = default)
    {
        var tableId = await _db.Orders
            .Where(o => o.Id == orderId)
            .Select(o => (Guid?)o.Session.TableId)
            .FirstOrDefaultAsync(ct);
        return tableId is null ? null : await GetByIdAsync(tableId.Value, ct);
    }

    public async Task<Table?> GetByServiceRequestIdAsync(Guid serviceRequestId, CancellationToken ct = default)
    {
        var tableId = await _db.ServiceRequests
            .Where(r => r.Id == serviceRequestId)
            .Select(r => (Guid?)r.TableId)
            .FirstOrDefaultAsync(ct);
        return tableId is null ? null : await GetByIdAsync(tableId.Value, ct);
    }

    public async Task<PaymentReferenceLookup?> LookupPaymentReferenceAsync(string paymentReference, CancellationToken ct = default)
    {
        if (string.IsNullOrEmpty(paymentReference) || paymentReference.Length > 100) return null;

        var row = await _db.Invoices
            .Where(i => i.PaymentReference == paymentReference)
            .Join(_db.TableSessions, i => i.SessionId, s => s.Id,
                (i, s) => new { s.TableId, SessionId = s.Id, s.Status })
            .FirstOrDefaultAsync(ct);

        return row is null ? null : new PaymentReferenceLookup(row.TableId, row.SessionId, row.Status == SessionStatus.Expired);
    }

    public async Task<int> NextTableNumberAsync(CancellationToken ct = default) =>
        (await _db.Tables.MaxAsync(t => (int?)t.TableNumber, ct) ?? 0) + 1;

    public void Add(Table table) => _db.Tables.Add(table);

    public void Remove(Table table) => _db.Tables.Remove(table);

    public Task<bool> HasSessionsAsync(Guid tableId, CancellationToken ct = default) =>
        _db.TableSessions.AsNoTracking().AnyAsync(s => s.TableId == tableId, ct);

    public Task<bool> HasOrdersAsync(Guid tableId, CancellationToken ct = default) =>
        _db.Orders.AsNoTracking()
            .Join(_db.TableSessions, o => o.SessionId, s => s.Id, (o, s) => new { s.TableId })
            .AnyAsync(x => x.TableId == tableId, ct);
}

public sealed class MenuRepository : IMenuRepository
{
    private readonly CafeDbContext _db;

    public MenuRepository(CafeDbContext db) => _db = db;

    public async Task<IReadOnlyList<MenuItem>> GetByIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct = default) =>
        await _db.MenuItems.Where(m => ids.Contains(m.Id)).ToListAsync(ct);

    public Task<MenuItem?> GetByIdAsync(Guid id, CancellationToken ct = default) =>
        _db.MenuItems.FirstOrDefaultAsync(m => m.Id == id, ct);

    public void Add(MenuItem item) => _db.MenuItems.Add(item);
}

public sealed class UserRepository : IUserRepository
{
    private readonly CafeDbContext _db;

    public UserRepository(CafeDbContext db) => _db = db;

    public Task<User?> GetByIdAsync(Guid id, CancellationToken ct = default) =>
        _db.Users.FirstOrDefaultAsync(u => u.Id == id, ct);
}
