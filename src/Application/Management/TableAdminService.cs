using System.Text.Json;
using CafeOrdering.Application.Abstractions;
using CafeOrdering.Application.Common;
using CafeOrdering.Domain.Audit;
using CafeOrdering.Domain.Authorization;
using CafeOrdering.Domain.Common;
using CafeOrdering.Domain.Enums;
using CafeOrdering.Domain.Tables;

namespace CafeOrdering.Application.Management;

public sealed record CreatedTable(Guid Id, int TableNumber, string TableCode);

public sealed class TableAdminService
{
    private readonly ITableRepository _tables;
    private readonly IUserRepository _users;
    private readonly ITokenGenerator _tokens;
    private readonly IAuditTrail _audit;
    private readonly IUnitOfWork _uow;
    private readonly TimeProvider _clock;

    public TableAdminService(ITableRepository tables, IUserRepository users, ITokenGenerator tokens, IAuditTrail audit, IUnitOfWork uow, TimeProvider clock)
    {
        _tables = tables;
        _users = users;
        _tokens = tokens;
        _audit = audit;
        _uow = uow;
        _clock = clock;
    }

    /// <summary>Adds a table with a fresh unguessable QR slug. The number defaults to the next free one.</summary>
    public async Task<CreatedTable> CreateAsync(Guid actorId, string zone, int? number, CancellationToken ct = default)
    {
        var actor = await _users.GetByIdAsync(actorId, ct) ?? throw new NotFoundException("User not found.");
        actor.EnsureCan(Permission.ManageTables);

        var tableNumber = number ?? await _tables.NextTableNumberAsync(ct);
        var table = Table.Create(_tokens.NewTableCode(), tableNumber, zone, _tokens.NewJoinPin());
        _tables.Add(table);
        _audit.Record(AuditLog.Create(AuditActorType.User, actor.Id, AuditActions.TableCreate, "Table", table.Id,
            JsonSerializer.Serialize(new { number = table.TableNumber, zone = table.Zone }), _clock.GetUtcNow()));
        await _uow.SaveChangesAsync(ct);
        return new CreatedTable(table.Id, table.TableNumber, table.TableCode);
    }

    /// <summary>Assigns (or clears, with null) the staff member who is alerted for this table.</summary>
    public async Task AssignStaffAsync(Guid actorId, Guid tableId, Guid? staffId, CancellationToken ct = default)
    {
        var actor = await _users.GetByIdAsync(actorId, ct) ?? throw new NotFoundException("User not found.");
        var table = await _tables.GetByIdAsync(tableId, ct) ?? throw new NotFoundException("Table not found.");
        var staff = staffId is null ? null : await _users.GetByIdAsync(staffId.Value, ct) ?? throw new NotFoundException("Staff member not found.");
        table.AssignStaff(actor, staff, _clock.GetUtcNow()); // domain event -> audit row
        await _uow.SaveChangesAsync(ct);
    }

    /// <summary>Disables (archives) a table so it can no longer start new sessions, preserving all records.</summary>
    public async Task DisableAsync(Guid actorId, Guid tableId, CancellationToken ct = default)
    {
        var actor = await _users.GetByIdAsync(actorId, ct) ?? throw new NotFoundException("User not found.");
        var table = await _tables.GetByIdAsync(tableId, ct) ?? throw new NotFoundException("Table not found.");
        table.Disable(actor, _clock.GetUtcNow());
        await _uow.SaveChangesAsync(ct);
    }

    /// <summary>Re-enables a previously disabled table.</summary>
    public async Task EnableAsync(Guid actorId, Guid tableId, CancellationToken ct = default)
    {
        var actor = await _users.GetByIdAsync(actorId, ct) ?? throw new NotFoundException("User not found.");
        var table = await _tables.GetByIdAsync(tableId, ct) ?? throw new NotFoundException("Table not found.");
        table.Enable(actor, _clock.GetUtcNow());
        await _uow.SaveChangesAsync(ct);
    }

    /// <summary>Forcibly stops an active/open table session, rotates the PIN, and makes the table available.</summary>
    public async Task ForceStopSessionAsync(Guid actorId, Guid tableId, CancellationToken ct = default)
    {
        var actor = await _users.GetByIdAsync(actorId, ct) ?? throw new NotFoundException("User not found.");
        var table = await _tables.GetByIdAsync(tableId, ct) ?? throw new NotFoundException("Table not found.");

        string pin;
        do { pin = _tokens.NewJoinPin(); } while (pin == table.CurrentSessionSecret);

        table.ForceStopSession(actor, pin, _clock.GetUtcNow());
        await _uow.SaveChangesAsync(ct);
    }

    /// <summary>
    /// Permanently deletes a table. Blocked when the table has any session (active or historical) or any
    /// order — the caller should use DisableAsync instead.
    /// </summary>
    public async Task DeleteAsync(Guid actorId, Guid tableId, CancellationToken ct = default)
    {
        var actor = await _users.GetByIdAsync(actorId, ct) ?? throw new NotFoundException("User not found.");
        var table = await _tables.GetByIdAsync(tableId, ct) ?? throw new NotFoundException("Table not found.");

        if (await _tables.HasSessionsAsync(tableId, ct))
            throw new DomainException(DomainErrors.TableHasSessions,
                $"Table {table.TableNumber} has session(s). Disable it instead to preserve records.");
        if (await _tables.HasOrdersAsync(tableId, ct))
            throw new DomainException(DomainErrors.TableHasOrders,
                $"Table {table.TableNumber} has orders. Disable it instead to preserve records.");

        table.Delete(actor, _clock.GetUtcNow());
        _tables.Remove(table); // TODO: add Remove to ITableRepository
        await _uow.SaveChangesAsync(ct);
    }
}
