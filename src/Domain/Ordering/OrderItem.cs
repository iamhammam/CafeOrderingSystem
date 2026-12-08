using CafeOrdering.Domain.Common;
using CafeOrdering.Domain.Menu;

namespace CafeOrdering.Domain.Ordering;

public sealed class OrderItem : Entity
{
    private OrderItem() { }

    public Guid OrderId { get; private set; }
    public Guid MenuItemId { get; private set; }
    public string ItemNameSnapshot { get; private set; } = string.Empty;
    public int Quantity { get; private set; }
    public decimal UnitPriceSnapshot { get; private set; }
    public string? Notes { get; private set; }
    public bool IsCancelled { get; private set; }
    public DateTimeOffset? CancelledAt { get; private set; }
    public Guid? CancelledByUserId { get; private set; }
    public string? CancelReason { get; private set; }

    public decimal LineTotal => UnitPriceSnapshot * Quantity;

    internal static OrderItem Create(Order order, MenuItem item, int quantity, string? notes)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (!item.IsAvailable)
            throw new DomainException(DomainErrors.MenuItemUnavailable, $"'{item.Name}' is currently unavailable.");
        if (quantity < 1 || quantity > OrderingRules.MaxQuantityPerLine)
            throw Guard.Invalid($"Quantity must be between 1 and {OrderingRules.MaxQuantityPerLine}.");

        return new OrderItem
        {
            Id = Guid.NewGuid(),
            OrderId = order.Id,
            MenuItemId = item.Id,
            ItemNameSnapshot = item.Name,
            Quantity = quantity,
            UnitPriceSnapshot = item.Price, // server-side snapshot: later menu price changes never affect this order
            Notes = Guard.OptionalText(notes, "Notes", OrderingRules.MaxNoteLength)
        };
    }

    internal void Cancel(Guid userId, string reason, DateTimeOffset now)
    {
        IsCancelled = true;
        CancelledAt = now;
        CancelledByUserId = userId;
        CancelReason = reason;
    }
}
