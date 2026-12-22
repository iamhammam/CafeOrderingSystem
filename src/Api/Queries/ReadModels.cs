using CafeOrdering.Api.Infrastructure;
using CafeOrdering.Application.Common;
using CafeOrdering.Domain.Enums;
using CafeOrdering.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CafeOrdering.Api.Queries;

public sealed record MenuItemDto(Guid Id, string Name, string Category, decimal Price, bool IsAvailable, int PrepTimeMinutes, string? ImageUrl, decimal DiscountPercent);
public sealed record OrderItemDto(Guid Id, string Name, int Quantity, decimal UnitPrice, string? Notes, bool IsCancelled);
public sealed record OrderDto(Guid Id, OrderStatus Status, DateTimeOffset CreatedAt, IReadOnlyList<OrderItemDto> Items);
public sealed record ServiceRequestDto(Guid Id, ServiceRequestType Type, ServiceRequestStatus Status, string? Note, DateTimeOffset CreatedAt);
public sealed record InvoiceDto(Guid Id, decimal SubTotal, decimal ServiceFee, decimal Tax, decimal Total, string Currency,
    PaymentMethod? Method, PaymentStatus Status, string? FailureReason);
public sealed record CliQInfoDto(string Alias, string Iban, string AccountName, decimal Amount, string Currency, string Reference);
public sealed record SessionViewDto(int TableNumber, string Zone, SessionStatus Status, string JoinPin,
    IReadOnlyList<OrderDto> Orders, IReadOnlyList<ServiceRequestDto> ServiceRequests, InvoiceDto? Invoice, CliQInfoDto? CliQ);

public sealed record KitchenItemDto(string Name, int Quantity, string? Notes);
public sealed record KitchenOrderDto(Guid Id, OrderStatus Status, DateTimeOffset CreatedAt, int TableNumber, string Zone,
    Guid? AssignedStaffId, IReadOnlyList<KitchenItemDto> Items);

public sealed record TableBoardDto(Guid Id, int TableNumber, string Zone, TableStatus Status, Guid? AssignedStaffId,
    decimal? InvoiceTotal, string? Currency, PaymentMethod? PaymentMethod, PaymentStatus? PaymentStatus,
    int OpenServiceRequests, int ReadyOrders);

public sealed record ServiceRequestBoardDto(Guid Id, ServiceRequestType Type, ServiceRequestStatus Status, string? Note,
    DateTimeOffset CreatedAt, int TableNumber, string Zone, Guid? AssignedStaffId);

public sealed record TableDetailDto(Guid Id, int TableNumber, string Zone, TableStatus Status, Guid? AssignedStaffId,
    SessionStatus? SessionStatus, string? JoinPin, IReadOnlyList<OrderDto> Orders,
    IReadOnlyList<ServiceRequestDto> ServiceRequests, InvoiceDto? Invoice);

public sealed record AdminTableDto(Guid Id, int TableNumber, string Zone, TableStatus Status, Guid? AssignedStaffId,
    string? AssignedStaffName, string TableCode, bool IsDisabled);

public sealed record UserDto(Guid Id, string Name, UserRole Role, bool IsActive, string? Username);

public sealed record AuditItemDto(Guid Id, DateTimeOffset CreatedAt, AuditActorType ActorType, Guid? ActorId, string? ActorName,
    string Action, string EntityType, Guid? EntityId, string? Details);

public sealed record AuditPageDto(int Total, int Page, int PageSize, IReadOnlyList<AuditItemDto> Items);

/// <summary>Read side: projections straight from the database (no aggregates loaded, nothing tracked).</summary>
public static class ReadModels
{
    public static async Task<IReadOnlyList<MenuItemDto>> MenuAsync(CafeDbContext db, CancellationToken ct) =>
        await db.MenuItems.AsNoTracking()
            .OrderBy(m => m.Category).ThenBy(m => m.Name)
            .Select(m => new MenuItemDto(m.Id, m.Name, m.Category, m.Price, m.IsAvailable, m.PrepTimeMinutes, m.ImageUrl, m.DiscountPercent))
            .ToListAsync(ct);

    public static async Task<SessionViewDto> SessionAsync(CafeDbContext db, string token, CliQOptions cliq, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(token) || token.Length > 128) throw new NotFoundException("Session not found.");

        var session = await db.TableSessions.AsNoTracking()
            .Where(s => s.SessionToken == token && s.Status != SessionStatus.Expired)
            .Select(s => new { s.Id, s.TableId, s.Status })
            .FirstOrDefaultAsync(ct) ?? throw new NotFoundException("Session not found.");

        var table = await db.Tables.AsNoTracking()
            .Where(t => t.Id == session.TableId)
            .Select(t => new { t.TableNumber, t.Zone, t.CurrentSessionSecret })
            .SingleAsync(ct);

        var orders = await db.Orders.AsNoTracking()
            .Where(o => o.SessionId == session.Id)
            .OrderBy(o => o.CreatedAt)
            .Select(o => new
            {
                o.Id,
                o.Status,
                o.CreatedAt,
                Items = o.Items.Select(i => new OrderItemDto(i.Id, i.ItemNameSnapshot, i.Quantity, i.UnitPriceSnapshot, i.Notes, i.IsCancelled)).ToList()
            })
            .ToListAsync(ct);

        var requests = await db.ServiceRequests.AsNoTracking()
            .Where(r => r.SessionId == session.Id)
            .OrderBy(r => r.CreatedAt)
            .Select(r => new ServiceRequestDto(r.Id, r.Type, r.Status, r.Note, r.CreatedAt))
            .ToListAsync(ct);

        var invoice = await db.Invoices.AsNoTracking()
            .Where(i => i.SessionId == session.Id)
            .Select(i => new InvoiceDto(i.Id, i.SubTotal, i.ServiceFeeAmount, i.TaxAmount, i.TotalAmount, i.Currency,
                i.PaymentMethod, i.PaymentStatus, i.FailureReason))
            .FirstOrDefaultAsync(ct);

        CliQInfoDto? cliqInfo = null;
        if (invoice is { Method: PaymentMethod.CliQ })
        {
            // The reference lets the cashier match the transfer to the table.
            var reference = $"T{table.TableNumber}-{invoice.Id.ToString("N")[..6].ToUpperInvariant()}";
            cliqInfo = new CliQInfoDto(cliq.Alias, cliq.Iban, cliq.AccountName, invoice.Total, invoice.Currency, reference);
        }

        return new SessionViewDto(
            table.TableNumber, table.Zone, session.Status, table.CurrentSessionSecret,
            orders.Select(o => new OrderDto(o.Id, o.Status, o.CreatedAt, o.Items)).ToList(),
            requests, invoice, cliqInfo);
    }

    public static async Task<IReadOnlyList<KitchenOrderDto>> KitchenQueueAsync(CafeDbContext db, CancellationToken ct)
    {
        var rows = await (
            from o in db.Orders.AsNoTracking()
            where o.Status == OrderStatus.Pending || o.Status == OrderStatus.Preparing || o.Status == OrderStatus.Ready
            join s in db.TableSessions on o.SessionId equals s.Id
            join t in db.Tables on s.TableId equals t.Id
            orderby o.CreatedAt
            select new
            {
                o.Id,
                o.Status,
                o.CreatedAt,
                t.TableNumber,
                t.Zone,
                t.AssignedStaffId,
                Items = o.Items.Where(i => !i.IsCancelled).Select(i => new KitchenItemDto(i.ItemNameSnapshot, i.Quantity, i.Notes)).ToList()
            }).ToListAsync(ct);

        return rows.Select(r => new KitchenOrderDto(r.Id, r.Status, r.CreatedAt, r.TableNumber, r.Zone, r.AssignedStaffId, r.Items)).ToList();
    }

    public static async Task<IReadOnlyList<TableBoardDto>> TableBoardAsync(CafeDbContext db, CancellationToken ct)
    {
        var tables = await db.Tables.AsNoTracking().OrderBy(t => t.TableNumber)
            .Select(t => new { t.Id, t.TableNumber, t.Zone, t.Status, t.AssignedStaffId })
            .ToListAsync(ct);

        var invoices = await (
            from i in db.Invoices.AsNoTracking()
            join s in db.TableSessions on i.SessionId equals s.Id
            where s.Status != SessionStatus.Expired
            select new { s.TableId, i.TotalAmount, i.Currency, i.PaymentMethod, i.PaymentStatus }).ToListAsync(ct);

        var openRequests = await db.ServiceRequests.AsNoTracking()
            .Where(r => r.Status == ServiceRequestStatus.Pending || r.Status == ServiceRequestStatus.Acknowledged)
            .GroupBy(r => r.TableId)
            .Select(g => new { TableId = g.Key, Count = g.Count() })
            .ToListAsync(ct);

        var readyOrders = await (
            from o in db.Orders.AsNoTracking()
            where o.Status == OrderStatus.Ready
            join s in db.TableSessions on o.SessionId equals s.Id
            group o by s.TableId into g
            select new { TableId = g.Key, Count = g.Count() }).ToListAsync(ct);

        var invoiceByTable = invoices.ToDictionary(x => x.TableId);
        var requestsByTable = openRequests.ToDictionary(x => x.TableId, x => x.Count);
        var readyByTable = readyOrders.ToDictionary(x => x.TableId, x => x.Count);

        return tables.Select(t =>
        {
            invoiceByTable.TryGetValue(t.Id, out var inv);
            return new TableBoardDto(
                t.Id, t.TableNumber, t.Zone, t.Status, t.AssignedStaffId,
                inv?.TotalAmount, inv?.Currency, inv?.PaymentMethod, inv?.PaymentStatus,
                requestsByTable.GetValueOrDefault(t.Id), readyByTable.GetValueOrDefault(t.Id));
        }).ToList();
    }

    public static async Task<IReadOnlyList<ServiceRequestBoardDto>> OpenServiceRequestsAsync(CafeDbContext db, CancellationToken ct) =>
        await (
            from r in db.ServiceRequests.AsNoTracking()
            where r.Status == ServiceRequestStatus.Pending || r.Status == ServiceRequestStatus.Acknowledged
            join t in db.Tables on r.TableId equals t.Id
            orderby r.CreatedAt
            select new ServiceRequestBoardDto(r.Id, r.Type, r.Status, r.Note, r.CreatedAt, t.TableNumber, t.Zone, t.AssignedStaffId)
        ).ToListAsync(ct);

    public static async Task<TableDetailDto> TableDetailAsync(CafeDbContext db, Guid tableId, CancellationToken ct)
    {
        var table = await db.Tables.AsNoTracking().Where(t => t.Id == tableId)
            .Select(t => new { t.Id, t.TableNumber, t.Zone, t.Status, t.AssignedStaffId, t.CurrentSessionSecret })
            .FirstOrDefaultAsync(ct) ?? throw new NotFoundException("Table not found.");

        var session = await db.TableSessions.AsNoTracking()
            .Where(s => s.TableId == tableId && s.Status != SessionStatus.Expired)
            .Select(s => new { s.Id, s.Status })
            .FirstOrDefaultAsync(ct);

        if (session is null)
            return new TableDetailDto(table.Id, table.TableNumber, table.Zone, table.Status, table.AssignedStaffId, null, null,
                new List<OrderDto>(), new List<ServiceRequestDto>(), null);

        var orders = await db.Orders.AsNoTracking()
            .Where(o => o.SessionId == session.Id)
            .OrderBy(o => o.CreatedAt)
            .Select(o => new
            {
                o.Id,
                o.Status,
                o.CreatedAt,
                Items = o.Items.Select(i => new OrderItemDto(i.Id, i.ItemNameSnapshot, i.Quantity, i.UnitPriceSnapshot, i.Notes, i.IsCancelled)).ToList()
            })
            .ToListAsync(ct);
        var requests = await db.ServiceRequests.AsNoTracking()
            .Where(r => r.SessionId == session.Id)
            .OrderBy(r => r.CreatedAt)
            .Select(r => new ServiceRequestDto(r.Id, r.Type, r.Status, r.Note, r.CreatedAt))
            .ToListAsync(ct);
        var invoice = await db.Invoices.AsNoTracking()
            .Where(i => i.SessionId == session.Id)
            .Select(i => new InvoiceDto(i.Id, i.SubTotal, i.ServiceFeeAmount, i.TaxAmount, i.TotalAmount, i.Currency,
                i.PaymentMethod, i.PaymentStatus, i.FailureReason))
            .FirstOrDefaultAsync(ct);

        return new TableDetailDto(table.Id, table.TableNumber, table.Zone, table.Status, table.AssignedStaffId,
            session.Status, table.CurrentSessionSecret,
            orders.Select(o => new OrderDto(o.Id, o.Status, o.CreatedAt, o.Items)).ToList(), requests, invoice);
    }

    public static async Task<IReadOnlyList<AdminTableDto>> AdminTablesAsync(CafeDbContext db, CancellationToken ct)
    {
        var rows = await (
            from t in db.Tables.AsNoTracking()
            join u in db.Users on t.AssignedStaffId equals (Guid?)u.Id into staff
            from u in staff.DefaultIfEmpty()
            orderby t.TableNumber
            select new { t.Id, t.TableNumber, t.Zone, t.Status, t.AssignedStaffId, StaffName = u.Name, t.TableCode, t.IsDisabled }
        ).ToListAsync(ct);
        return rows.Select(r => new AdminTableDto(r.Id, r.TableNumber, r.Zone, r.Status, r.AssignedStaffId, r.StaffName, r.TableCode, r.IsDisabled)).ToList();
    }

    public static async Task<IReadOnlyList<UserDto>> UsersAsync(CafeDbContext db, CancellationToken ct)
    {
        var rows = await (
            from u in db.Users.AsNoTracking()
            join c in db.UserCredentials on u.Id equals c.UserId into credentials
            from c in credentials.DefaultIfEmpty()
            orderby u.Role, u.Name
            select new { u.Id, u.Name, u.Role, u.IsActive, Username = c.Username }
        ).ToListAsync(ct);
        return rows.Select(r => new UserDto(r.Id, r.Name, r.Role, r.IsActive, r.Username)).ToList();
    }

    public static async Task<AuditPageDto> AuditAsync(
        CafeDbContext db, DateTimeOffset? fromUtc, DateTimeOffset? toUtc, Guid? actorId, string? action, string? entityType,
        int page, int pageSize, CancellationToken ct)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var query = db.AuditLogs.AsNoTracking().AsQueryable();
        if (fromUtc is { } fromValue) query = query.Where(a => a.CreatedAt >= fromValue);
        if (toUtc is { } toValue) query = query.Where(a => a.CreatedAt <= toValue);
        if (actorId is { } actorValue) query = query.Where(a => a.ActorId == actorValue);
        if (!string.IsNullOrWhiteSpace(action)) query = query.Where(a => a.Action == action);
        if (!string.IsNullOrWhiteSpace(entityType)) query = query.Where(a => a.EntityType == entityType);

        var total = await query.CountAsync(ct);
        var rows = await (
            from a in query
            join u in db.Users on a.ActorId equals (Guid?)u.Id into actors
            from u in actors.DefaultIfEmpty()
            orderby a.CreatedAt descending
            select new { a.Id, a.CreatedAt, a.ActorType, a.ActorId, ActorName = u.Name, a.Action, a.EntityType, a.EntityId, a.Details }
        ).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);

        return new AuditPageDto(total, page, pageSize,
            rows.Select(r => new AuditItemDto(r.Id, r.CreatedAt, r.ActorType, r.ActorId, r.ActorName, r.Action, r.EntityType, r.EntityId, r.Details)).ToList());
    }
}
