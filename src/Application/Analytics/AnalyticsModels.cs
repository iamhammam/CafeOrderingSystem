using CafeOrdering.Domain.Enums;

namespace CafeOrdering.Application.Analytics;

// ---- input rows (plain data loaded by the query layer) ----
public sealed record InvoiceRow(Guid Id, Guid TableId, DateTimeOffset CreatedAt, DateTimeOffset? PaidAt, PaymentMethod? Method,
    PaymentStatus Status, decimal Total, Guid? ConfirmedByUserId);

public sealed record OrderRow(Guid Id, Guid TableId, DateTimeOffset CreatedAt, DateTimeOffset? ReadyAt, DateTimeOffset? ServedAt,
    OrderStatus Status, Guid? PreparedByBaristaId, Guid? ServedByStaffId);

public sealed record SoldItemRow(string Name, int Quantity, decimal UnitPrice, OrderStatus OrderStatus, bool ItemCancelled,
    DateTimeOffset OrderCreatedAt, Guid TableId, Guid? PreparedByBaristaId, Guid? ServedByStaffId);

public sealed record TableRow(Guid Id, int Number, Guid? AssignedStaffId);

public sealed record UserRow(Guid Id, string Name, UserRole Role, bool IsActive);

/// <summary>Date range is inclusive and already in UTC. Method/PaymentStatus filter the money section, OrderStatus the order/item/timing sections, Staff and dates filter everything.</summary>
public sealed record AnalyticsFilter(
    DateTimeOffset FromUtc, DateTimeOffset ToUtc, Guid? StaffId = null, PaymentMethod? Method = null,
    PaymentStatus? PaymentStatus = null, OrderStatus? OrderStatus = null);

public sealed record AnalyticsInput(
    IReadOnlyList<InvoiceRow> Invoices, IReadOnlyList<OrderRow> Orders, IReadOnlyList<SoldItemRow> Items,
    IReadOnlyList<TableRow> Tables, IReadOnlyList<UserRow> Users, AnalyticsFilter Filter,
    DateTimeOffset Now, TimeZoneInfo TimeZone, TimeSpan ServiceDelayThreshold);

// ---- output ----
public sealed record MethodRevenue(PaymentMethod Method, decimal Total, int Count);
public sealed record StatusTotal(PaymentStatus Status, decimal Total, int Count);
public sealed record DailyRevenue(string Date, decimal Total, int Count);
public sealed record RevenueSummary(decimal Total, int PaidCount, decimal AverageTicket,
    IReadOnlyList<MethodRevenue> ByMethod, IReadOnlyList<StatusTotal> ByStatus);
public sealed record TopItem(string Name, int Quantity, decimal Revenue);
public sealed record TimingSummary(double? AveragePrepSeconds, double? AverageServiceDelaySeconds, double? AverageTotalSeconds,
    int PreparedCount, int ServedCount, int DelayedCount);
public sealed record OrderStatusCounts(int Pending, int Preparing, int Ready, int Served, int Cancelled);
public sealed record StaffPerformance(Guid UserId, string Name, UserRole Role,
    int OrdersPrepared, double? AveragePrepSeconds,
    int OrdersServed, double? AverageServiceDelaySeconds, int DelayedServices,
    int PaymentsConfirmed, decimal AmountConfirmed,
    int TablesAssigned, IReadOnlyList<int> TablesHandled);

public sealed record AnalyticsReport(
    RevenueSummary Revenue, IReadOnlyList<DailyRevenue> Daily, IReadOnlyList<TopItem> TopItems,
    TimingSummary Timing, OrderStatusCounts Orders, IReadOnlyList<StaffPerformance> Staff);
