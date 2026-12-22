using CafeOrdering.Domain.Authorization;
using CafeOrdering.Domain.Common;
using CafeOrdering.Domain.Events;
using CafeOrdering.Domain.Users;

namespace CafeOrdering.Domain.Menu;

public sealed class MenuItem : Entity
{
    public const decimal MaxPrice = 1000m;
    public const int MaxPriceDecimals = 3; // JOD has 3 decimals (fils)
    public const int MaxPrepTimeMinutes = 240;

    private MenuItem() { }

    public string Name { get; private set; } = string.Empty;
    public string Category { get; private set; } = string.Empty;
    public decimal Price { get; private set; }
    public bool IsAvailable { get; private set; }
    public int PrepTimeMinutes { get; private set; }
    public string? ImageUrl { get; private set; }
    public decimal DiscountPercent { get; private set; } // 0-100, applied to price

    public static MenuItem Create(string name, string category, decimal price, int prepTimeMinutes, bool isAvailable = true)
    {
        EnsureValidPrice(price);
        EnsureValidPrepTime(prepTimeMinutes);
        return new MenuItem
        {
            Id = Guid.NewGuid(),
            Name = Guard.NotBlank(name, "Name", 100),
            Category = Guard.NotBlank(category, "Category", 50),
            Price = price,
            PrepTimeMinutes = prepTimeMinutes,
            IsAvailable = isAvailable,
            DiscountPercent = 0m
        };
    }

    /// <summary>Price changes never touch existing orders: those keep their <c>UnitPriceSnapshot</c>.</summary>
    public void ChangePrice(User actor, decimal newPrice, DateTimeOffset now)
    {
        actor.EnsureCan(Permission.ManageMenu);
        EnsureValidPrice(newPrice);
        if (newPrice == Price) return;

        var old = Price;
        Price = newPrice;
        Raise(new MenuItemPriceChanged(Id, Name, old, newPrice, actor.Id, now));
    }

    public void SetAvailability(User actor, bool isAvailable, DateTimeOffset now)
    {
        actor.EnsureCan(Permission.ToggleMenuAvailability);
        if (isAvailable == IsAvailable) return;

        IsAvailable = isAvailable;
        Raise(new MenuItemAvailabilityChanged(Id, Name, isAvailable, actor.Id, now));
    }

    private static void EnsureValidPrice(decimal price)
    {
        if (price <= 0 || price > MaxPrice) throw Guard.Invalid($"Price must be greater than 0 and at most {MaxPrice}.");
        if (decimal.Round(price, MaxPriceDecimals) != price) throw Guard.Invalid($"Price can have at most {MaxPriceDecimals} decimal places.");
    }

    private static void EnsureValidPrepTime(int minutes)
    {
        if (minutes < 0 || minutes > MaxPrepTimeMinutes) throw Guard.Invalid($"Preparation time must be between 0 and {MaxPrepTimeMinutes} minutes.");
    }

    private static void EnsureValidDiscountPercent(decimal percent)
    {
        if (percent < 0 || percent > 100) throw Guard.Invalid("Discount percent must be between 0 and 100.");
    }

    public void ChangeName(User actor, string newName, DateTimeOffset now)
    {
        actor.EnsureCan(Permission.ManageMenu);
        var next = Guard.NotBlank(newName, "Name", 100);
        if (next == Name) return;
        var old = Name;
        Name = next;
        Raise(new MenuItemNameChanged(Id, old, Name, actor.Id, now));
    }

    public void ChangeDiscount(User actor, decimal newDiscountPercent, DateTimeOffset now)
    {
        actor.EnsureCan(Permission.ManageMenu);
        EnsureValidDiscountPercent(newDiscountPercent);
        if (newDiscountPercent == DiscountPercent) return;
        var old = DiscountPercent;
        DiscountPercent = newDiscountPercent;
        Raise(new MenuItemDiscountChanged(Id, Name, old, DiscountPercent, actor.Id, now));
    }

    public void UploadPhoto(User actor, string imageUrl, DateTimeOffset now)
    {
        actor.EnsureCan(Permission.ManageMenu);
        if (string.IsNullOrWhiteSpace(imageUrl)) throw Guard.Invalid("Image URL is required.");
        ImageUrl = imageUrl.Trim();
        Raise(new MenuItemPhotoUploaded(Id, Name, ImageUrl, actor.Id, now));
    }
}
