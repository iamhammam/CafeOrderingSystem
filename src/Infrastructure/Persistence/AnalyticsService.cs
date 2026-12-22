using CafeOrdering.Application.Analytics;
using Microsoft.EntityFrameworkCore;

namespace CafeOrdering.Infrastructure.Persistence;

/// <summary>
/// Loads only the columns the report needs (no aggregates tracked, no SQL decimal maths) and hands them to the pure
/// <see cref="AnalyticsCalculator"/>. Ranges are capped by the caller, so loading rows is cheap and portable.
/// </summary>
public sealed class AnalyticsService
{
    private readonly CafeDbContext _db;
    private readonly TimeProvider _clock;

    public AnalyticsService(CafeDbContext db, TimeProvider clock)
    {
        _db = db;
        _clock = clock;
    }

    public async Task<AnalyticsReport> GetReportAsync(AnalyticsFilter filter, TimeZoneInfo timeZone, TimeSpan serviceDelayThreshold, CancellationToken ct = default)
    {
        var fromUtc = filter.FromUtc;
        var toUtc = filter.ToUtc;
        var invoiceLowerBound = fromUtc.AddDays(-2); // an invoice can be paid shortly after it was created

        var invoices = await (
            from i in _db.Invoices.AsNoTracking()
            join s in _db.TableSessions on i.SessionId equals s.Id
            where i.CreatedAt >= invoiceLowerBound && i.CreatedAt <= toUtc
            select new InvoiceRow(i.Id, s.TableId, i.CreatedAt, i.PaidAt, i.PaymentMethod, i.PaymentStatus, i.TotalAmount, i.ConfirmedByUserId)
        ).ToListAsync(ct);

        var orders = await (
            from o in _db.Orders.AsNoTracking()
            join s in _db.TableSessions on o.SessionId equals s.Id
            where o.CreatedAt >= fromUtc && o.CreatedAt <= toUtc
            select new OrderRow(o.Id, s.TableId, o.CreatedAt, o.ReadyAt, o.ServedAt, o.Status, o.PreparedByBaristaId, o.ServedByStaffId)
        ).ToListAsync(ct);

        var items = await (
            from i in _db.OrderItems.AsNoTracking()
            join o in _db.Orders on i.OrderId equals o.Id
            join s in _db.TableSessions on o.SessionId equals s.Id
            where o.CreatedAt >= fromUtc && o.CreatedAt <= toUtc
            select new SoldItemRow(i.ItemNameSnapshot, i.Quantity, i.UnitPriceSnapshot, o.Status, i.IsCancelled, o.CreatedAt, s.TableId, o.PreparedByBaristaId, o.ServedByStaffId)
        ).ToListAsync(ct);

        var tables = await _db.Tables.AsNoTracking()
            .Select(t => new TableRow(t.Id, t.TableNumber, t.AssignedStaffId)).ToListAsync(ct);
        var users = await _db.Users.AsNoTracking()
            .Select(u => new UserRow(u.Id, u.Name, u.Role, u.IsActive)).ToListAsync(ct);

        return AnalyticsCalculator.Calculate(new AnalyticsInput(
            invoices, orders, items, tables, users, filter, _clock.GetUtcNow(), timeZone, serviceDelayThreshold));
    }
}
