using CafeOrdering.Application.Abstractions;
using CafeOrdering.Application.Common;
using CafeOrdering.Domain.Billing;
using CafeOrdering.Domain.Common;
using CafeOrdering.Domain.Enums;
using CafeOrdering.Domain.Ordering;
using CafeOrdering.Domain.Sessions;
using CafeOrdering.Domain.Tables;
using CafeOrdering.Domain.Users;

namespace CafeOrdering.Application.Sessions;

public sealed record ScanResult(string SessionToken, int TableNumber, string JoinPin);
public sealed record RedirectInfo(TableStatus Status, string? SessionToken, int TableNumber, string? JoinPin);
public sealed record OrderRequestLine(Guid MenuItemId, int Quantity, string? Notes = null);

public sealed record InvoiceSummary(
    Guid InvoiceId, decimal SubTotal, decimal ServiceFee, decimal Tax, decimal Total, string Currency,
    PaymentMethod? Method, PaymentStatus Status)
{
    public static InvoiceSummary From(Invoice i) =>
        new(i.Id, i.SubTotal, i.ServiceFeeAmount, i.TaxAmount, i.TotalAmount, i.Currency, i.PaymentMethod, i.PaymentStatus);
}

/// <summary>
/// Use cases of the customer QR flow and the staff settlement/reset actions. Every method = load aggregate,
/// call the domain, save once. All business rules live in the domain; this class only orchestrates.
/// </summary>
public sealed class TableSessionService
{
    private readonly ITableRepository _tables;
    private readonly IMenuRepository _menu;
    private readonly IUserRepository _users;
    private readonly IUnitOfWork _uow;
    private readonly ITokenGenerator _tokens;
    private readonly IPricingCalculator _pricing;
    private readonly TimeProvider _clock;

    public TableSessionService(
        ITableRepository tables, IMenuRepository menu, IUserRepository users, IUnitOfWork uow,
        ITokenGenerator tokens, IPricingCalculator pricing, TimeProvider clock)
    {
        _tables = tables;
        _menu = menu;
        _users = users;
        _uow = uow;
        _tokens = tokens;
        _pricing = pricing;
        _clock = clock;
    }

    // ------------------------------------------------------------------ customer

    /// <summary>
    /// QR scan: creates a brand-new session with a fresh unguessable token. Refused while the table is occupied.
    /// When the request carries a join PIN (from the scanned QR URL), it must match the table's current PIN:
    /// after a reset the PIN rotates, so a stale QR with the old PIN is rejected.
    /// </summary>
    public async Task<ScanResult> ScanAsync(string tableCode, string? requiredJoinPin, CancellationToken ct = default)
    {
        var table = await _tables.GetByCodeAsync(tableCode, ct) ?? throw new NotFoundException("Table not found.");
        if (requiredJoinPin is not null && !table.VerifyJoinPin(requiredJoinPin))
            throw new DomainException(DomainErrors.QrPinMismatch, "Invalid join PIN for this table.");
        var token = _tokens.NewSessionToken();
        table.StartSession(token, _clock.GetUtcNow());
        await _uow.SaveChangesAsync(ct);
        return new ScanResult(token, table.TableNumber, table.CurrentSessionSecret);
    }

    /// <summary>
    /// Gets redirect info for the static QR flow. Does not modify state unless table is Available.
    /// - Available: creates new session, returns session token
    /// - Occupied: returns join PIN for companion join
    /// - Other: returns 410 (session ended)
    /// </summary>
    public async Task<RedirectInfo> GetRedirectInfoAsync(string tableCode, CancellationToken ct = default)
    {
        var table = await _tables.GetByCodeAsync(tableCode, ct) ?? throw new NotFoundException("Table not found.");

        if (table.Status == TableStatus.Available)
        {
            var token = _tokens.NewSessionToken();
            table.StartSession(token, _clock.GetUtcNow());
            await _uow.SaveChangesAsync(ct);
            return new RedirectInfo(TableStatus.Available, token, table.TableNumber, table.CurrentSessionSecret);
        }

        if (table.Status == TableStatus.Occupied)
        {
            return new RedirectInfo(TableStatus.Occupied, null, table.TableNumber, table.CurrentSessionSecret);
        }

        // Billing, Closed, or any other state - session has ended
        return new RedirectInfo(table.Status, null, table.TableNumber, table.CurrentSessionSecret);
    }

    /// <summary>A companion joins a running session with the join PIN. (Rate-limit this endpoint in the API layer.)</summary>
    public async Task<string> JoinAsync(string tableCode, string pin, CancellationToken ct = default)
    {
        var table = await _tables.GetByCodeAsync(tableCode, ct) ?? throw new NotFoundException("Table not found.");
        if (table.Status != TableStatus.Occupied || !table.VerifyJoinPin(pin))
            throw new DomainException(DomainErrors.Forbidden, "Invalid PIN, or the table is not occupied.");
        return table.CurrentSession!.SessionToken;
    }

    public async Task<Guid> PlaceOrderAsync(string sessionToken, IReadOnlyCollection<OrderRequestLine> lines, CancellationToken ct = default)
    {
        var (table, _) = await RequireSessionAsync(sessionToken, ct);
        if (lines is null || lines.Count == 0)
            throw new DomainException(DomainErrors.Validation, "An order must contain at least one item.");

        var ids = lines.Select(l => l.MenuItemId).Distinct().ToList();
        var items = (await _menu.GetByIdsAsync(ids, ct)).ToDictionary(m => m.Id);
        var orderLines = new List<OrderLine>();
        foreach (var line in lines)
        {
            if (!items.TryGetValue(line.MenuItemId, out var item)) throw new NotFoundException("Menu item not found.");
            orderLines.Add(new OrderLine(item, line.Quantity, line.Notes)); // price comes from the DB, never from the client
        }

        var order = table.PlaceOrder(orderLines, _clock.GetUtcNow());
        await _uow.SaveChangesAsync(ct);
        return order.Id;
    }

    public async Task<InvoiceSummary> RequestBillAsync(string sessionToken, CancellationToken ct = default)
    {
        var (table, _) = await RequireSessionAsync(sessionToken, ct);
        var invoice = table.RequestBill(_pricing, _clock.GetUtcNow());
        await _uow.SaveChangesAsync(ct);
        return InvoiceSummary.From(invoice);
    }

    public async Task ReopenOrderingAsync(string sessionToken, CancellationToken ct = default)
    {
        var (table, _) = await RequireSessionAsync(sessionToken, ct);
        table.ReopenOrdering(_clock.GetUtcNow());
        await _uow.SaveChangesAsync(ct);
    }

    /// <summary>Cash or CliQ. Visa goes through IVisaPaymentService.StartAsync.</summary>
    public async Task<InvoiceSummary> ChoosePaymentMethodAsync(string sessionToken, PaymentMethod method, CancellationToken ct = default)
    {
        if (method == PaymentMethod.Visa)
            throw new DomainException(DomainErrors.Validation, "Card payments are started through the Visa payment flow.");
        var (table, session) = await RequireSessionAsync(sessionToken, ct);
        table.ChoosePaymentMethod(method, _clock.GetUtcNow());
        await _uow.SaveChangesAsync(ct);
        return InvoiceSummary.From(session.Invoice!);
    }

    public async Task<Guid> RequestServiceAsync(string sessionToken, ServiceRequestType type, string? note, CancellationToken ct = default)
    {
        var (table, _) = await RequireSessionAsync(sessionToken, ct);
        var request = table.RequestService(type, note, _clock.GetUtcNow());
        await _uow.SaveChangesAsync(ct);
        return request.Id;
    }

    // ------------------------------------------------------------------ staff

    public async Task ConfirmCashAsync(Guid tableId, Guid actorId, CancellationToken ct = default)
    {
        var (table, actor) = await RequireTableAndActorAsync(tableId, actorId, ct);
        table.ConfirmCashPayment(actor, _clock.GetUtcNow());
        await _uow.SaveChangesAsync(ct);
    }

    public async Task ConfirmCliQAsync(Guid tableId, Guid actorId, string? transferReference, CancellationToken ct = default)
    {
        var (table, actor) = await RequireTableAndActorAsync(tableId, actorId, ct);
        table.ConfirmCliQPayment(actor, transferReference, _clock.GetUtcNow());
        await _uow.SaveChangesAsync(ct);
    }

    /// <summary>"Complete &amp; Reset Table": expires the session, rotates the join PIN, table becomes Available.</summary>
    public async Task CompleteAndResetAsync(Guid tableId, Guid actorId, CancellationToken ct = default)
    {
        var (table, actor) = await RequireTableAndActorAsync(tableId, actorId, ct);
        table.CompleteAndReset(actor, NewPinFor(table), _clock.GetUtcNow());
        await _uow.SaveChangesAsync(ct);
    }

    public async Task AbandonSessionAsync(Guid tableId, Guid actorId, CancellationToken ct = default)
    {
        var (table, actor) = await RequireTableAndActorAsync(tableId, actorId, ct);
        table.AbandonSession(actor, NewPinFor(table), _clock.GetUtcNow());
        await _uow.SaveChangesAsync(ct);
    }

    // ------------------------------------------------------------------ helpers

    private string NewPinFor(Table table)
    {
        string pin;
        do { pin = _tokens.NewJoinPin(); } while (pin == table.CurrentSessionSecret);
        return pin;
    }

    private async Task<(Table Table, TableSession Session)> RequireSessionAsync(string sessionToken, CancellationToken ct)
    {
        var table = await _tables.GetBySessionTokenAsync(sessionToken, ct) ?? throw new NotFoundException("Session not found.");
        var session = table.CurrentSession;
        if (session is null || !session.AcceptsToken(sessionToken)) throw new NotFoundException("Session not found.");
        return (table, session);
    }

    private async Task<(Table Table, User Actor)> RequireTableAndActorAsync(Guid tableId, Guid actorId, CancellationToken ct)
    {
        var table = await _tables.GetByIdAsync(tableId, ct) ?? throw new NotFoundException("Table not found.");
        var actor = await _users.GetByIdAsync(actorId, ct) ?? throw new NotFoundException("User not found.");
        return (table, actor);
    }
}
