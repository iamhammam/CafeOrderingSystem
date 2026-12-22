using CafeOrdering.Application.Analytics;
using CafeOrdering.Domain.Enums;

namespace CafeOrdering.Tests;

public class AnalyticsCalculatorTests
{
    private static readonly TimeZoneInfo Zone = TimeZoneInfo.CreateCustomTimeZone("test+3", TimeSpan.FromHours(3), "test", "test");
    private static readonly DateOnly Day = new(2026, 12, 7);

    private static readonly Guid StaffA = Guid.NewGuid();
    private static readonly Guid StaffB = Guid.NewGuid();
    private static readonly Guid Barista = Guid.NewGuid();
    private static readonly Guid Manager = Guid.NewGuid();
    private static readonly Guid Table1 = Guid.NewGuid();
    private static readonly Guid Table2 = Guid.NewGuid();

    /// <summary>A local (UTC+3) time on the report day.</summary>
    private static DateTimeOffset At(int hour, int minute = 0) => new(2026, 12, 7, hour, minute, 0, TimeSpan.FromHours(3));

    private static readonly TableRow[] Tables = { new(Table1, 1, StaffA), new(Table2, 2, StaffB) };
    private static readonly UserRow[] Users =
    {
        new(Manager, "Mona", UserRole.Manager, true),
        new(StaffA, "Sami", UserRole.Staff, true),
        new(StaffB, "Lina", UserRole.Staff, true),
        new(Barista, "Bassam", UserRole.Barista, true)
    };

    private static InvoiceRow Invoice(decimal total, PaymentStatus status, PaymentMethod? method, DateTimeOffset created,
        DateTimeOffset? paidAt = null, Guid? confirmedBy = null, Guid? table = null) =>
        new(Guid.NewGuid(), table ?? Table1, created, paidAt, method, status, total, confirmedBy);

    private static OrderRow Order(DateTimeOffset created, DateTimeOffset? ready, DateTimeOffset? served, OrderStatus status,
        Guid? servedBy = null, Guid? preparedBy = null, Guid? table = null) =>
        new(Guid.NewGuid(), table ?? Table1, created, ready, served, status, preparedBy, servedBy);

    private static SoldItemRow Item(string name, int qty, decimal price, OrderStatus orderStatus = OrderStatus.Served, bool cancelled = false) =>
        new(name, qty, price, orderStatus, cancelled, At(10), Table1, Barista, StaffA);

    private static AnalyticsReport Run(
        IEnumerable<InvoiceRow>? invoices = null, IEnumerable<OrderRow>? orders = null, IEnumerable<SoldItemRow>? items = null,
        AnalyticsFilter? filter = null, DateTimeOffset? now = null, IEnumerable<UserRow>? users = null, DateOnly? to = null)
    {
        var (start, end) = DateRange.FromLocalDates(Day, to ?? Day, Zone);
        return AnalyticsCalculator.Calculate(new AnalyticsInput(
            (invoices ?? Array.Empty<InvoiceRow>()).ToList(), (orders ?? Array.Empty<OrderRow>()).ToList(),
            (items ?? Array.Empty<SoldItemRow>()).ToList(), Tables, (users ?? Users).ToList(),
            filter ?? new AnalyticsFilter(start, end), now ?? At(23), Zone, TimeSpan.FromMinutes(5)));
    }

    private static AnalyticsFilter Filter(Guid? staff = null, PaymentMethod? method = null, PaymentStatus? payment = null, OrderStatus? order = null, DateOnly? to = null)
    {
        var (start, end) = DateRange.FromLocalDates(Day, to ?? Day, Zone);
        return new AnalyticsFilter(start, end, staff, method, payment, order);
    }

    private static InvoiceRow[] SampleInvoices() => new[]
    {
        Invoice(10.000m, PaymentStatus.Paid, PaymentMethod.Cash, At(12), At(12, 5), StaffA),
        Invoice(20.500m, PaymentStatus.Paid, PaymentMethod.Visa, At(13), At(13, 10), null),
        Invoice(5.250m, PaymentStatus.Paid, PaymentMethod.CliQ, At(14), At(14, 10), StaffB, Table2),
        Invoice(7.000m, PaymentStatus.Unpaid, PaymentMethod.Cash, At(15)),
        Invoice(3.000m, PaymentStatus.Failed, PaymentMethod.CliQ, At(16), null, null, Table2)
    };

    // ------------------------------------------------------------------ money

    [Fact]
    public void Revenue_is_the_sum_of_paid_invoices_split_by_method_and_status()
    {
        var report = Run(SampleInvoices());

        Assert.Equal(35.750m, report.Revenue.Total);
        Assert.Equal(3, report.Revenue.PaidCount);
        Assert.Equal(11.917m, report.Revenue.AverageTicket); // 35.750 / 3 rounded to fils

        Assert.Equal(new[] { PaymentMethod.Cash, PaymentMethod.Visa, PaymentMethod.CliQ }, report.Revenue.ByMethod.Select(m => m.Method).ToArray());
        Assert.Equal(10.000m, report.Revenue.ByMethod.Single(m => m.Method == PaymentMethod.Cash).Total);
        Assert.Equal(20.500m, report.Revenue.ByMethod.Single(m => m.Method == PaymentMethod.Visa).Total);
        Assert.Equal(5.250m, report.Revenue.ByMethod.Single(m => m.Method == PaymentMethod.CliQ).Total);

        Assert.Equal((35.750m, 3), (report.Revenue.ByStatus.Single(s => s.Status == PaymentStatus.Paid).Total, report.Revenue.ByStatus.Single(s => s.Status == PaymentStatus.Paid).Count));
        Assert.Equal(7.000m, report.Revenue.ByStatus.Single(s => s.Status == PaymentStatus.Unpaid).Total);
        Assert.Equal(3.000m, report.Revenue.ByStatus.Single(s => s.Status == PaymentStatus.Failed).Total);
        Assert.Equal(0m, report.Revenue.ByStatus.Single(s => s.Status == PaymentStatus.PendingVerification).Total);
    }

    [Fact]
    public void An_invoice_belongs_to_the_day_it_was_paid_not_the_day_it_was_created()
    {
        var invoices = new[]
        {
            Invoice(8.000m, PaymentStatus.Paid, PaymentMethod.Cash, At(0, 0).AddMinutes(-10), At(0, 10), StaffA),   // created yesterday 23:50, paid today
            Invoice(9.000m, PaymentStatus.Paid, PaymentMethod.Cash, At(23, 50), At(23, 50).AddMinutes(20), StaffA), // paid tomorrow
            Invoice(1.000m, PaymentStatus.Paid, PaymentMethod.Cash, At(12), At(12, 1), StaffA)
        };

        var report = Run(invoices);

        Assert.Equal(9.000m, report.Revenue.Total);
        Assert.Equal(2, report.Revenue.PaidCount);
    }

    [Fact]
    public void Daily_revenue_uses_the_cafe_time_zone_and_includes_empty_days()
    {
        var invoices = new[]
        {
            // 22:30 UTC on Dec 6 is 01:30 on Dec 7 in the café (UTC+3)
            Invoice(4.000m, PaymentStatus.Paid, PaymentMethod.Cash, new DateTimeOffset(2026, 12, 6, 22, 0, 0, TimeSpan.Zero),
                new DateTimeOffset(2026, 12, 6, 22, 30, 0, TimeSpan.Zero), StaffA),
            Invoice(6.000m, PaymentStatus.Paid, PaymentMethod.Visa, At(12), At(12, 5)),
            Invoice(2.000m, PaymentStatus.Paid, PaymentMethod.Cash, At(12), new DateTimeOffset(2026, 12, 8, 9, 0, 0, TimeSpan.FromHours(3)), StaffA)
        };
        var (start, end) = DateRange.FromLocalDates(new DateOnly(2026, 12, 6), new DateOnly(2026, 12, 8), Zone);

        var report = Run(invoices, filter: new AnalyticsFilter(start, end));

        Assert.Equal(new[] { "2026-12-06", "2026-12-07", "2026-12-08" }, report.Daily.Select(d => d.Date).ToArray());
        Assert.Equal(new[] { 0m, 10.000m, 2.000m }, report.Daily.Select(d => d.Total).ToArray());
        Assert.Equal(new[] { 0, 2, 1 }, report.Daily.Select(d => d.Count).ToArray());
    }

    [Fact]
    public void Method_and_payment_status_filters_apply_to_the_money_section()
    {
        var visaOnly = Run(SampleInvoices(), filter: Filter(method: PaymentMethod.Visa));
        Assert.Equal(20.500m, visaOnly.Revenue.Total);
        Assert.Equal(1, visaOnly.Revenue.PaidCount);

        var unpaidOnly = Run(SampleInvoices(), filter: Filter(payment: PaymentStatus.Unpaid));
        Assert.Equal(0m, unpaidOnly.Revenue.Total);
        Assert.Equal(7.000m, unpaidOnly.Revenue.ByStatus.Single(s => s.Status == PaymentStatus.Unpaid).Total);
        Assert.Equal(0m, unpaidOnly.Revenue.ByStatus.Single(s => s.Status == PaymentStatus.Paid).Total);
    }

    [Fact]
    public void The_staff_filter_keeps_invoices_confirmed_by_that_person_or_on_their_tables()
    {
        var forA = Run(SampleInvoices(), filter: Filter(staff: StaffA));
        // cash confirmed by A (table 1) + visa on table 1 (assigned to A); B's CliQ on table 2 is excluded
        Assert.Equal(30.500m, forA.Revenue.Total);

        var forB = Run(SampleInvoices(), filter: Filter(staff: StaffB));
        Assert.Equal(5.250m, forB.Revenue.Total);
    }

    // ------------------------------------------------------------------ items

    [Fact]
    public void Top_items_group_by_name_and_ignore_cancelled_items_and_orders()
    {
        var items = new[]
        {
            Item("Latte", 2, 2.750m), Item("Latte", 1, 2.750m), Item("Cake", 1, 3.250m), Item("Espresso", 3, 1.500m),
            Item("Latte", 9, 2.750m, cancelled: true),                      // cancelled item
            Item("Cake", 5, 3.250m, orderStatus: OrderStatus.Cancelled)     // cancelled order
        };

        var report = Run(items: items);

        Assert.Equal(3, report.TopItems.Count);
        Assert.Equal("Latte", report.TopItems[0].Name);   // 3 sold, 8.250 - ties on quantity are broken by revenue
        Assert.Equal(3, report.TopItems[0].Quantity);
        Assert.Equal(8.250m, report.TopItems[0].Revenue);
        Assert.Equal("Espresso", report.TopItems[1].Name);
        Assert.Equal(4.500m, report.TopItems[1].Revenue);
        Assert.Equal("Cake", report.TopItems[2].Name);
        Assert.Equal(1, report.TopItems[2].Quantity);
    }

    [Fact]
    public void Only_the_ten_best_sellers_are_listed()
    {
        var items = Enumerable.Range(1, 15).Select(i => Item($"Item {i:00}", i, 1.000m)).ToArray();
        var report = Run(items: items);
        Assert.Equal(10, report.TopItems.Count);
        Assert.Equal("Item 15", report.TopItems[0].Name);
    }

    // ------------------------------------------------------------------ timing

    private static OrderRow[] TimedOrders() => new[]
    {
        Order(At(10), At(10, 5), At(10, 8), OrderStatus.Served, servedBy: StaffA, preparedBy: Barista),          // prep 300s, delay 180s, total 480s
        Order(At(11), At(11, 10), At(11, 20), OrderStatus.Served, servedBy: StaffB, preparedBy: Barista, table: Table2), // prep 600s, delay 600s (late)
        Order(At(12), At(12, 4), null, OrderStatus.Ready, preparedBy: Barista)                                    // ready, still waiting at 12:20 (late)
    };

    [Fact]
    public void Timing_averages_preparation_service_delay_and_counts_delays()
    {
        var report = Run(orders: TimedOrders(), now: At(12, 20));

        Assert.Equal(380d, report.Timing.AveragePrepSeconds);          // (300 + 600 + 240) / 3
        Assert.Equal(390d, report.Timing.AverageServiceDelaySeconds);  // (180 + 600) / 2
        Assert.Equal(840d, report.Timing.AverageTotalSeconds);         // (480 + 1200) / 2
        Assert.Equal(3, report.Timing.PreparedCount);
        Assert.Equal(2, report.Timing.ServedCount);
        Assert.Equal(2, report.Timing.DelayedCount);
    }

    [Fact]
    public void A_ready_order_is_not_delayed_until_the_threshold_passes()
    {
        var orders = new[] { Order(At(12), At(12, 4), null, OrderStatus.Ready) };
        Assert.Equal(0, Run(orders: orders, now: At(12, 8)).Timing.DelayedCount);
        Assert.Equal(1, Run(orders: orders, now: At(12, 10)).Timing.DelayedCount);
    }

    [Fact]
    public void Order_status_counts_include_cancelled_and_respect_the_status_filter()
    {
        var orders = new[]
        {
            Order(At(10), null, null, OrderStatus.Pending), Order(At(10, 1), null, null, OrderStatus.Preparing),
            Order(At(10, 2), At(10, 5), null, OrderStatus.Ready), Order(At(10, 3), At(10, 5), At(10, 6), OrderStatus.Served),
            Order(At(10, 4), null, null, OrderStatus.Cancelled), Order(At(10, 5), null, null, OrderStatus.Cancelled)
        };

        var all = Run(orders: orders);
        Assert.Equal(new OrderStatusCounts(1, 1, 1, 1, 2), all.Orders);

        var cancelled = Run(orders: orders, filter: Filter(order: OrderStatus.Cancelled));
        Assert.Equal(new OrderStatusCounts(0, 0, 0, 0, 2), cancelled.Orders);
    }

    // ------------------------------------------------------------------ staff accountability

    [Fact]
    public void Staff_performance_shows_who_prepared_served_confirmed_and_which_tables_they_handled()
    {
        var invoices = SampleInvoices();
        var report = Run(invoices, TimedOrders(), now: At(12, 20));

        var sami = report.Staff.Single(s => s.UserId == StaffA);
        Assert.Equal(1, sami.OrdersServed);
        Assert.Equal(180d, sami.AverageServiceDelaySeconds);
        Assert.Equal(0, sami.DelayedServices);
        Assert.Equal(1, sami.PaymentsConfirmed);
        Assert.Equal(10.000m, sami.AmountConfirmed);
        Assert.Equal(1, sami.TablesAssigned);
        Assert.Equal(new[] { 1 }, sami.TablesHandled.ToArray());

        var lina = report.Staff.Single(s => s.UserId == StaffB);
        Assert.Equal(1, lina.OrdersServed);
        Assert.Equal(1, lina.DelayedServices);              // served 10 minutes after ready
        Assert.Equal(5.250m, lina.AmountConfirmed);
        Assert.Equal(new[] { 2 }, lina.TablesHandled.ToArray());

        var bassam = report.Staff.Single(s => s.UserId == Barista);
        Assert.Equal(3, bassam.OrdersPrepared);
        Assert.Equal(380d, bassam.AveragePrepSeconds);
        Assert.Equal(0, bassam.OrdersServed);
    }

    [Fact]
    public void The_staff_filter_lists_only_that_person_and_only_active_or_busy_users_appear()
    {
        var onlyLina = Run(SampleInvoices(), TimedOrders(), filter: Filter(staff: StaffB));
        Assert.Equal(StaffB, onlyLina.Staff.Single().UserId);

        var gone = new UserRow(Guid.NewGuid(), "Former", UserRole.Staff, false);
        var busyGone = new UserRow(StaffB, "Lina", UserRole.Staff, false); // inactive but worked today
        var report = Run(SampleInvoices(), TimedOrders(), users: Users.Where(u => u.Id != StaffB).Concat(new[] { gone, busyGone }));
        Assert.DoesNotContain(report.Staff, s => s.UserId == gone.Id);
        Assert.Contains(report.Staff, s => s.UserId == StaffB);
    }

    // ------------------------------------------------------------------ edge cases

    [Fact]
    public void An_empty_period_gives_a_zero_report_without_dividing_by_zero()
    {
        var report = Run();

        Assert.Equal(0m, report.Revenue.Total);
        Assert.Equal(0m, report.Revenue.AverageTicket);
        Assert.Single(report.Daily);
        Assert.Empty(report.TopItems);
        Assert.Null(report.Timing.AveragePrepSeconds);
        Assert.Null(report.Timing.AverageServiceDelaySeconds);
        Assert.Equal(new OrderStatusCounts(0, 0, 0, 0, 0), report.Orders);
        Assert.All(report.Staff, s => Assert.Equal(0, s.OrdersServed));
    }

    [Fact]
    public void Records_outside_the_range_are_ignored_everywhere()
    {
        var yesterday = At(10).AddDays(-1);
        var report = Run(
            invoices: new[] { Invoice(50m, PaymentStatus.Paid, PaymentMethod.Cash, yesterday, yesterday.AddMinutes(5), StaffA) },
            orders: new[] { Order(yesterday, yesterday.AddMinutes(5), yesterday.AddMinutes(8), OrderStatus.Served, StaffA, Barista) },
            items: new[] { new SoldItemRow("Latte", 5, 2.750m, OrderStatus.Served, false, yesterday, Table1, Barista, StaffA) });

        Assert.Equal(0m, report.Revenue.Total);
        Assert.Empty(report.TopItems);
        Assert.Equal(0, report.Timing.ServedCount);
        Assert.Equal(0, report.Staff.Single(s => s.UserId == StaffA).OrdersServed);
    }
}

public class DateRangeTests
{
    private static readonly TimeZoneInfo Zone = TimeZoneInfo.CreateCustomTimeZone("test+3", TimeSpan.FromHours(3), "test", "test");

    [Fact]
    public void Local_days_become_an_inclusive_utc_range()
    {
        var (start, end) = DateRange.FromLocalDates(new DateOnly(2026, 12, 7), new DateOnly(2026, 12, 8), Zone);

        Assert.Equal(new DateTimeOffset(2026, 12, 6, 21, 0, 0, TimeSpan.Zero), start);
        Assert.Equal(new DateTimeOffset(2026, 12, 8, 21, 0, 0, TimeSpan.Zero).AddTicks(-1), end);
    }

    [Fact]
    public void A_range_must_not_run_backwards()
    {
        Assert.Throws<ArgumentException>(() => DateRange.FromLocalDates(new DateOnly(2026, 12, 8), new DateOnly(2026, 12, 7), Zone));
    }

    [Fact]
    public void Local_date_follows_the_zone()
    {
        Assert.Equal(new DateOnly(2026, 12, 7), DateRange.LocalDate(new DateTimeOffset(2026, 12, 6, 21, 30, 0, TimeSpan.Zero), Zone));
        Assert.Equal(new DateOnly(2026, 12, 6), DateRange.LocalDate(new DateTimeOffset(2026, 12, 6, 20, 59, 0, TimeSpan.Zero), Zone));
    }

    [Fact]
    public void An_unknown_zone_falls_back_instead_of_failing()
    {
        Assert.NotNull(CafeTimeZone.Resolve("Nowhere/Nothing"));
        Assert.NotNull(CafeTimeZone.Resolve(null));
    }
}
