using CafeOrdering.Domain.Enums;

namespace CafeOrdering.Application.Analytics;

/// <summary>Pure maths over already-loaded rows (no database): easy to test, identical on every provider.</summary>
public static class AnalyticsCalculator
{
    public static AnalyticsReport Calculate(AnalyticsInput input)
    {
        var f = input.Filter;
        var tableAssigned = input.Tables.ToDictionary(t => t.Id, t => t.AssignedStaffId);
        var tableNumber = input.Tables.ToDictionary(t => t.Id, t => t.Number);

        bool InRange(DateTimeOffset at) => at >= f.FromUtc && at <= f.ToUtc;
        bool StaffMatches(Guid tableId, Guid? a, Guid? b = null)
        {
            if (f.StaffId is null) return true;
            return a == f.StaffId || b == f.StaffId || (tableAssigned.TryGetValue(tableId, out var assigned) && assigned == f.StaffId);
        }

        // ------------------------------------------------------------ money
        var invoices = input.Invoices
            .Where(i => InRange(i.PaidAt ?? i.CreatedAt))
            .Where(i => f.Method is null || i.Method == f.Method)
            .Where(i => f.PaymentStatus is null || i.Status == f.PaymentStatus)
            .Where(i => StaffMatches(i.TableId, i.ConfirmedByUserId))
            .ToList();
        var paid = invoices.Where(i => i.Status == PaymentStatus.Paid).ToList();
        var paidTotal = paid.Sum(i => i.Total);

        var revenue = new RevenueSummary(
            paidTotal,
            paid.Count,
            paid.Count == 0 ? 0m : decimal.Round(paidTotal / paid.Count, 3, MidpointRounding.AwayFromZero),
            Enum.GetValues<PaymentMethod>()
                .Select(m => new MethodRevenue(m, paid.Where(i => i.Method == m).Sum(i => i.Total), paid.Count(i => i.Method == m)))
                .ToList(),
            Enum.GetValues<PaymentStatus>()
                .Select(s => new StatusTotal(s, invoices.Where(i => i.Status == s).Sum(i => i.Total), invoices.Count(i => i.Status == s)))
                .ToList());

        // ------------------------------------------------------------ daily revenue (café-local days, empty days included)
        var firstDay = DateRange.LocalDate(f.FromUtc, input.TimeZone);
        var lastDay = DateRange.LocalDate(f.ToUtc, input.TimeZone);
        var byDay = paid
            .GroupBy(i => DateRange.LocalDate(i.PaidAt ?? i.CreatedAt, input.TimeZone))
            .ToDictionary(g => g.Key, g => (Total: g.Sum(i => i.Total), Count: g.Count()));
        var daily = new List<DailyRevenue>();
        for (var day = firstDay; day <= lastDay; day = day.AddDays(1))
        {
            byDay.TryGetValue(day, out var entry);
            daily.Add(new DailyRevenue(day.ToString("yyyy-MM-dd"), entry.Total, entry.Count));
        }

        // ------------------------------------------------------------ orders, timing, items
        var rangeOrders = input.Orders.Where(o => InRange(o.CreatedAt)).ToList();
        var orders = rangeOrders
            .Where(o => f.OrderStatus is null || o.Status == f.OrderStatus)
            .Where(o => StaffMatches(o.TableId, o.PreparedByBaristaId, o.ServedByStaffId))
            .ToList();

        bool IsDelayed(OrderRow o) =>
            (o.ServedAt is { } served && o.ReadyAt is { } ready && served - ready > input.ServiceDelayThreshold)
            || (o.Status == OrderStatus.Ready && o.ReadyAt is { } waitingSince && input.Now - waitingSince > input.ServiceDelayThreshold);

        var timing = new TimingSummary(
            Average(orders.Where(o => o.ReadyAt is not null).Select(o => Seconds(o.CreatedAt, o.ReadyAt!.Value))),
            Average(orders.Where(o => o.ServedAt is not null && o.ReadyAt is not null).Select(o => Seconds(o.ReadyAt!.Value, o.ServedAt!.Value))),
            Average(orders.Where(o => o.ServedAt is not null).Select(o => Seconds(o.CreatedAt, o.ServedAt!.Value))),
            orders.Count(o => o.ReadyAt is not null),
            orders.Count(o => o.ServedAt is not null),
            orders.Count(IsDelayed));

        var statusCounts = new OrderStatusCounts(
            orders.Count(o => o.Status == OrderStatus.Pending),
            orders.Count(o => o.Status == OrderStatus.Preparing),
            orders.Count(o => o.Status == OrderStatus.Ready),
            orders.Count(o => o.Status == OrderStatus.Served),
            orders.Count(o => o.Status == OrderStatus.Cancelled));

        var topItems = input.Items
            .Where(i => InRange(i.OrderCreatedAt) && !i.ItemCancelled && i.OrderStatus != OrderStatus.Cancelled)
            .Where(i => f.OrderStatus is null || i.OrderStatus == f.OrderStatus)
            .Where(i => StaffMatches(i.TableId, i.PreparedByBaristaId, i.ServedByStaffId))
            .GroupBy(i => i.Name)
            .Select(g => new TopItem(g.Key, g.Sum(i => i.Quantity), g.Sum(i => i.UnitPrice * i.Quantity)))
            .OrderByDescending(t => t.Quantity).ThenByDescending(t => t.Revenue).ThenBy(t => t.Name, StringComparer.Ordinal)
            .Take(10)
            .ToList();

        // ------------------------------------------------------------ staff accountability (date range only; the staff filter picks who is listed)
        var rangePaid = input.Invoices
            .Where(i => i.Status == PaymentStatus.Paid && InRange(i.PaidAt ?? i.CreatedAt))
            .ToList();

        var staff = new List<StaffPerformance>();
        foreach (var user in input.Users.Where(u => f.StaffId is null || u.Id == f.StaffId).OrderBy(u => u.Role).ThenBy(u => u.Name, StringComparer.Ordinal))
        {
            var prepared = rangeOrders.Where(o => o.PreparedByBaristaId == user.Id).ToList();
            var served = rangeOrders.Where(o => o.ServedByStaffId == user.Id).ToList();
            var confirmed = rangePaid.Where(i => i.ConfirmedByUserId == user.Id).ToList();

            var handled = served.Select(o => o.TableId).Concat(confirmed.Select(i => i.TableId)).Distinct()
                .Where(tableNumber.ContainsKey).Select(id => tableNumber[id]).OrderBy(n => n).ToList();
            var activity = prepared.Count + served.Count + confirmed.Count;
            if (!user.IsActive && activity == 0) continue;

            staff.Add(new StaffPerformance(
                user.Id, user.Name, user.Role,
                prepared.Count,
                Average(prepared.Where(o => o.ReadyAt is not null).Select(o => Seconds(o.CreatedAt, o.ReadyAt!.Value))),
                served.Count,
                Average(served.Where(o => o.ReadyAt is not null).Select(o => Seconds(o.ReadyAt!.Value, o.ServedAt!.Value))),
                served.Count(IsDelayed),
                confirmed.Count,
                confirmed.Sum(i => i.Total),
                input.Tables.Count(t => t.AssignedStaffId == user.Id),
                handled));
        }

        return new AnalyticsReport(revenue, daily, topItems, timing, statusCounts, staff);
    }

    private static double Seconds(DateTimeOffset from, DateTimeOffset to) => Math.Max(0, (to - from).TotalSeconds);

    private static double? Average(IEnumerable<double> values)
    {
        var list = values.ToList();
        return list.Count == 0 ? null : Math.Round(list.Average(), 1);
    }
}
