using CafeOrdering.Application.Abstractions;
using CafeOrdering.Domain.Enums;
using CafeOrdering.Domain.Menu;
using CafeOrdering.Domain.Tables;
using CafeOrdering.Domain.Users;
using Microsoft.EntityFrameworkCore;

namespace CafeOrdering.Infrastructure.Persistence;

public sealed record SeedSummary(int Users, int Tables, int MenuItems);

public static class DbInitializer
{
    /// <summary>Applies migrations when the project has any; otherwise creates the schema directly (development / tests).</summary>
    public static async Task MigrateAsync(CafeDbContext db, CancellationToken ct = default)
    {
        if (db.Database.GetMigrations().Any()) await db.Database.MigrateAsync(ct);
        else await db.Database.EnsureCreatedAsync(ct);
    }

    /// <summary>Realistic demo data. Idempotent: does nothing when users already exist. Never run in production.</summary>
    public static async Task<SeedSummary?> SeedDemoDataAsync(
        CafeDbContext db, ITokenGenerator tokens, TimeProvider clock, CancellationToken ct = default)
    {
        if (await db.Users.AnyAsync(ct)) return null;
        var now = clock.GetUtcNow();

        var manager = User.Create("Mona Haddad", UserRole.Manager);
        var sami = User.Create("Sami Nasser", UserRole.Staff);
        var lina = User.Create("Lina Khoury", UserRole.Staff);
        var users = new List<User>
        {
            manager, sami, lina,
            User.Create("Bassam Odeh", UserRole.Barista),
            User.Create("Rania Salem", UserRole.Barista)
        };

        // 8 tables in the main hall (Sami) and 4 on the terrace (Lina).
        var tables = new List<Table>();
        for (var n = 1; n <= 12; n++)
        {
            var table = Table.Create(tokens.NewTableCode(), n, n <= 8 ? "Main Hall" : "Terrace", tokens.NewJoinPin());
            table.AssignStaff(manager, n <= 8 ? sami : lina, now);
            table.ClearDomainEvents(); // seeding is not an auditable business action
            tables.Add(table);
        }

        var menu = BuildMenu();

        db.Users.AddRange(users);
        db.Tables.AddRange(tables);
        db.MenuItems.AddRange(menu);
        await db.SaveChangesAsync(ct);
        return new SeedSummary(users.Count, tables.Count, menu.Count);
    }

    private static List<MenuItem> BuildMenu() => new()
    {
        // Hot coffee
        MenuItem.Create("Espresso", "Coffee", 1.500m, 2),
        MenuItem.Create("Americano", "Coffee", 2.000m, 3),
        MenuItem.Create("Cappuccino", "Coffee", 2.500m, 4),
        MenuItem.Create("Latte", "Coffee", 2.750m, 4),
        MenuItem.Create("Flat White", "Coffee", 2.750m, 4),
        MenuItem.Create("Mocha", "Coffee", 3.000m, 5),
        MenuItem.Create("Turkish Coffee", "Coffee", 1.750m, 5),
        MenuItem.Create("Arabic Coffee", "Coffee", 1.500m, 3),
        // Cold & other drinks
        MenuItem.Create("Iced Latte", "Cold Drinks", 3.000m, 4),
        MenuItem.Create("Lemon Mint", "Cold Drinks", 2.250m, 3),
        MenuItem.Create("Fresh Orange Juice", "Cold Drinks", 2.500m, 3),
        MenuItem.Create("Hot Chocolate", "Hot Drinks", 2.750m, 4),
        MenuItem.Create("Black Tea", "Hot Drinks", 1.250m, 3),
        MenuItem.Create("Mint Tea", "Hot Drinks", 1.500m, 3),
        MenuItem.Create("Mineral Water", "Cold Drinks", 0.500m, 1),
        MenuItem.Create("Sparkling Water", "Cold Drinks", 1.000m, 1),
        // Bakery & dessert
        MenuItem.Create("Croissant", "Bakery", 1.750m, 2),
        MenuItem.Create("Cheese Croissant", "Bakery", 2.250m, 3),
        MenuItem.Create("Chocolate Cake", "Dessert", 3.250m, 2),
        MenuItem.Create("Cheesecake", "Dessert", 3.500m, 2),
        MenuItem.Create("Knafeh", "Dessert", 3.000m, 6),
        MenuItem.Create("Baklava", "Dessert", 2.500m, 2),
        // Savory
        MenuItem.Create("Club Sandwich", "Food", 4.500m, 10),
        MenuItem.Create("Falafel Wrap", "Food", 2.500m, 6)
    };
}
