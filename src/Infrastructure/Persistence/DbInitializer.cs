using System.Data;
using System.Data.Common;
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
        await db.Database.EnsureCreatedAsync(ct);
        try
        {
            await db.Database.ExecuteSqlRawAsync("ALTER TABLE MenuItems ADD COLUMN ImageUrl TEXT NULL;", ct);
        }
        catch { /* column already exists */ }

        await EnsureDiscountPercentAsync(db, ct);
    }

    /// <summary>
    /// Repairs the DiscountPercent column. Older builds added it as nullable TEXT, while EF maps the property as a
    /// non-nullable decimal stored as INTEGER (fils). A NULL or TEXT value makes the whole menu query fail with
    /// "The data is NULL at ordinal N". Adds the column when missing and swaps it to INTEGER NOT NULL DEFAULT 0
    /// when it is not. Safe to run on every startup.
    /// </summary>
    private static async Task EnsureDiscountPercentAsync(CafeDbContext db, CancellationToken ct)
    {
        var conn = db.Database.GetDbConnection();
        if (conn.State != ConnectionState.Open) await conn.OpenAsync(ct);

        var column = await ReadColumnAsync(conn, "MenuItems", "DiscountPercent", ct);
        if (column is null)
        {
            await db.Database.ExecuteSqlRawAsync("ALTER TABLE MenuItems ADD COLUMN DiscountPercent INTEGER NOT NULL DEFAULT 0;", ct);
            return;
        }

        if (string.Equals(column.Value.Type, "INTEGER", StringComparison.OrdinalIgnoreCase) && column.Value.NotNull)
        {
            // Already correct; sweep legacy NULLs defensively.
            await db.Database.ExecuteSqlRawAsync("UPDATE MenuItems SET DiscountPercent = 0 WHERE DiscountPercent IS NULL;", ct);
            return;
        }

        // Legacy column was added as nullable TEXT by an older build. SQLite cannot ALTER a column's storage type,
        // so swap it: copy the values (NULLs become 0) into a temp INTEGER column, drop the old one, rename.
        await using var tx = await conn.BeginTransactionAsync(ct);
        await ExecuteAsync(conn, tx, "ALTER TABLE \"MenuItems\" ADD COLUMN \"DiscountPercent__fix\" INTEGER NOT NULL DEFAULT 0;", ct);
        await ExecuteAsync(conn, tx, "UPDATE \"MenuItems\" SET \"DiscountPercent__fix\" = CAST(COALESCE(\"DiscountPercent\", 0) AS INTEGER);", ct);
        await ExecuteAsync(conn, tx, "ALTER TABLE \"MenuItems\" DROP COLUMN \"DiscountPercent\";", ct);
        await ExecuteAsync(conn, tx, "ALTER TABLE \"MenuItems\" RENAME COLUMN \"DiscountPercent__fix\" TO \"DiscountPercent\";", ct);
        await tx.CommitAsync(ct);
    }

    private static async Task<(string Type, bool NotNull)?> ReadColumnAsync(DbConnection conn, string table, string column, CancellationToken ct)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = $"PRAGMA table_info(\"{table}\");";
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            if (reader.GetString(1) != column) continue;
            return (reader.GetString(2), reader.GetInt32(3) != 0);
        }
        return null;
    }

    private static async Task ExecuteAsync(DbConnection conn, DbTransaction tx, string sql, CancellationToken ct)
    {
        await using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = sql;
        await cmd.ExecuteNonQueryAsync(ct);
    }

    /// <summary>
    /// Realistic demo data. Idempotent: does nothing when users already exist. Never run in production.
    /// When <paramref name="hasher"/> and <paramref name="demoPassword"/> are given, demo logins are created too
    /// (usernames: manager, sami, lina, bassam, rania).
    /// </summary>
    public static async Task<SeedSummary?> SeedDemoDataAsync(
        CafeDbContext db, ITokenGenerator tokens, TimeProvider clock,
        IPasswordHasher? hasher = null, string? demoPassword = null, CancellationToken ct = default)
    {
        if (await db.Users.AnyAsync(ct)) return null;
        var now = clock.GetUtcNow();

        var manager = User.Create("Mona Haddad", UserRole.Manager);
        var sami = User.Create("Sami Nasser", UserRole.Staff);
        var lina = User.Create("Lina Khoury", UserRole.Staff);
        var bassam = User.Create("Bassam Odeh", UserRole.Barista);
        var rania = User.Create("Rania Salem", UserRole.Barista);
        var users = new List<User> { manager, sami, lina, bassam, rania };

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

        if (hasher is not null && demoPassword is not null)
        {
            if (!PasswordPolicy.IsAcceptable(demoPassword))
                throw new ArgumentException($"Demo password must be at least {PasswordPolicy.MinLength} characters.", nameof(demoPassword));
            var logins = new (string Username, User User)[]
            {
                ("manager", manager), ("sami", sami), ("lina", lina), ("bassam", bassam), ("rania", rania)
            };
            foreach (var (username, user) in logins)
                db.UserCredentials.Add(UserCredential.Create(user.Id, username, hasher.Hash(demoPassword), now));
        }

        await db.SaveChangesAsync(ct);
        return new SeedSummary(users.Count, tables.Count, menu.Count);
    }

    /// <summary>Production bootstrap: when the database has no users at all, creates the first Manager from configuration.</summary>
    public static async Task<bool> EnsureBootstrapManagerAsync(
        CafeDbContext db, IPasswordHasher hasher, TimeProvider clock, string username, string password, CancellationToken ct = default)
    {
        if (await db.Users.AnyAsync(ct)) return false;
        if (!PasswordPolicy.IsAcceptable(password))
            throw new ArgumentException($"Bootstrap manager password must be at least {PasswordPolicy.MinLength} characters.", nameof(password));

        var manager = User.Create("Manager", UserRole.Manager);
        db.Users.Add(manager);
        db.UserCredentials.Add(UserCredential.Create(manager.Id, username, hasher.Hash(password), clock.GetUtcNow()));
        await db.SaveChangesAsync(ct);
        return true;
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
