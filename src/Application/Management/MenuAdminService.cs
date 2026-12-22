using System.Text.Json;
using CafeOrdering.Application.Abstractions;
using CafeOrdering.Application.Common;
using CafeOrdering.Domain.Audit;
using CafeOrdering.Domain.Authorization;
using CafeOrdering.Domain.Enums;
using CafeOrdering.Domain.Menu;
using CafeOrdering.Domain.Users;

namespace CafeOrdering.Application.Management;

/// <summary>Menu management. Price changes are manager-only; marking an item unavailable is also allowed for baristas and staff.</summary>
public sealed class MenuAdminService
{
    private readonly IMenuRepository _menu;
    private readonly IUserRepository _users;
    private readonly IAuditTrail _audit;
    private readonly IUnitOfWork _uow;
    private readonly TimeProvider _clock;

    public MenuAdminService(IMenuRepository menu, IUserRepository users, IAuditTrail audit, IUnitOfWork uow, TimeProvider clock)
    {
        _menu = menu;
        _users = users;
        _audit = audit;
        _uow = uow;
        _clock = clock;
    }

    public async Task<Guid> CreateAsync(Guid actorId, string name, string category, decimal price, int prepTimeMinutes, CancellationToken ct = default)
    {
        var actor = await RequireActorAsync(actorId, ct);
        actor.EnsureCan(Permission.ManageMenu);

        var item = MenuItem.Create(name, category, price, prepTimeMinutes);
        _menu.Add(item);
        _audit.Record(AuditLog.Create(AuditActorType.User, actor.Id, AuditActions.MenuCreate, "MenuItem", item.Id,
            JsonSerializer.Serialize(new { name = item.Name, category = item.Category, price = item.Price }), _clock.GetUtcNow()));
        await _uow.SaveChangesAsync(ct);
        return item.Id;
    }

    public async Task ChangePriceAsync(Guid actorId, Guid itemId, decimal newPrice, CancellationToken ct = default)
    {
        var actor = await RequireActorAsync(actorId, ct);
        var item = await _menu.GetByIdAsync(itemId, ct) ?? throw new NotFoundException("Menu item not found.");
        item.ChangePrice(actor, newPrice, _clock.GetUtcNow()); // domain event -> audit row
        await _uow.SaveChangesAsync(ct);
    }

    public async Task SetAvailabilityAsync(Guid actorId, Guid itemId, bool isAvailable, CancellationToken ct = default)
    {
        var actor = await RequireActorAsync(actorId, ct);
        var item = await _menu.GetByIdAsync(itemId, ct) ?? throw new NotFoundException("Menu item not found.");
        item.SetAvailability(actor, isAvailable, _clock.GetUtcNow());
        await _uow.SaveChangesAsync(ct);
    }

    public async Task ChangeNameAsync(Guid actorId, Guid itemId, string newName, CancellationToken ct = default)
    {
        var actor = await RequireActorAsync(actorId, ct);
        var item = await _menu.GetByIdAsync(itemId, ct) ?? throw new NotFoundException("Menu item not found.");
        item.ChangeName(actor, newName, _clock.GetUtcNow());
        await _uow.SaveChangesAsync(ct);
    }

    public async Task ChangeDiscountAsync(Guid actorId, Guid itemId, decimal newDiscountPercent, CancellationToken ct = default)
    {
        var actor = await RequireActorAsync(actorId, ct);
        var item = await _menu.GetByIdAsync(itemId, ct) ?? throw new NotFoundException("Menu item not found.");
        item.ChangeDiscount(actor, newDiscountPercent, _clock.GetUtcNow());
        await _uow.SaveChangesAsync(ct);
    }

    public async Task UploadPhotoAsync(Guid actorId, Guid itemId, string imageUrl, CancellationToken ct = default)
    {
        var actor = await RequireActorAsync(actorId, ct);
        var item = await _menu.GetByIdAsync(itemId, ct) ?? throw new NotFoundException("Menu item not found.");
        item.UploadPhoto(actor, imageUrl, _clock.GetUtcNow());
        await _uow.SaveChangesAsync(ct);
    }

    private async Task<User> RequireActorAsync(Guid id, CancellationToken ct) =>
        await _users.GetByIdAsync(id, ct) ?? throw new NotFoundException("User not found.");
}
