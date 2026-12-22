using CafeOrdering.Application.Analytics;
using CafeOrdering.Application.Common;
using CafeOrdering.Application.Management;
using CafeOrdering.Application.Orders;
using CafeOrdering.Application.Sessions;
using CafeOrdering.Domain.Audit;
using CafeOrdering.Domain.Common;
using CafeOrdering.Domain.Enums;
using CafeOrdering.Infrastructure.Persistence;
using CafeOrdering.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;

namespace CafeOrdering.Infrastructure.Tests;

public class MenuAdminTests
{
    private static MenuAdminService Menu(Env env, CafeDbContext db) =>
        new MenuAdminService(new MenuRepository(db), new UserRepository(db), db, db, env.Clock);

    [Fact]
    public async Task Manager_creates_an_item_and_it_is_audited()
    {
        using var env = await Env.CreateAsync();
        var manager = await env.UserIdAsync(UserRole.Manager);
        Guid id;
        await using (var db = env.Db()) id = await Menu(env, db).CreateAsync(manager, "Affogato", "Dessert", 3.500m, 4);

        await using var check = env.Db();
        var item = await check.MenuItems.SingleAsync(m => m.Id == id);
        Assert.Equal(3.500m, item.Price);
        Assert.True(item.IsAvailable);
        var log = await check.AuditLogs.SingleAsync(a => a.Action == AuditActions.MenuCreate);
        Assert.Equal(manager, log.ActorId);
        Assert.Contains("Affogato", log.Details);
    }

    [Fact]
    public async Task Only_the_manager_creates_items_or_changes_prices()
    {
        using var env = await Env.CreateAsync();
        var staff = await env.UserIdAsync(UserRole.Staff);
        var barista = await env.UserIdAsync(UserRole.Barista);
        var latte = await env.MenuIdAsync("Latte");

        await using var db = env.Db();
        var svc = Menu(env, db);
        Assert.Equal(DomainErrors.Forbidden, (await Assert.ThrowsAsync<DomainException>(() => svc.CreateAsync(staff, "X", "Y", 1m, 1))).Code);
        Assert.Equal(DomainErrors.Forbidden, (await Assert.ThrowsAsync<DomainException>(() => svc.ChangePriceAsync(barista, latte, 9m))).Code);
        Assert.Equal(2.750m, (await new MenuRepository(db).GetByIdAsync(latte))!.Price);
    }

    [Fact]
    public async Task A_price_change_keeps_the_old_orders_and_is_audited_with_old_and_new_values()
    {
        using var env = await Env.CreateAsync();
        var manager = await env.UserIdAsync(UserRole.Manager);
        var latte = await env.MenuIdAsync("Latte");
        var code = await env.TableCodeAsync(1);
        ScanResult scan;
        await using (var db = env.Db()) scan = await env.Sessions(db).ScanAsync(code, null);
        await using (var db = env.Db()) await env.Sessions(db).PlaceOrderAsync(scan.SessionToken, new[] { new OrderRequestLine(latte, 1) });

        await using (var db = env.Db()) await Menu(env, db).ChangePriceAsync(manager, latte, 3.000m);

        await using var check = env.Db();
        Assert.Equal(2.750m, (await check.OrderItems.SingleAsync()).UnitPriceSnapshot);
        Assert.Equal(3.000m, (await check.MenuItems.SingleAsync(m => m.Id == latte)).Price);
        var log = await check.AuditLogs.SingleAsync(a => a.Action == AuditActions.MenuPriceChange);
        Assert.Contains("2.75", log.Details);
        Assert.Contains("3", log.Details);
    }

    [Fact]
    public async Task Baristas_and_staff_can_mark_items_unavailable_and_guests_can_no_longer_order_them()
    {
        using var env = await Env.CreateAsync();
        var barista = await env.UserIdAsync(UserRole.Barista);
        var latte = await env.MenuIdAsync("Latte");
        var code = await env.TableCodeAsync(2);
        ScanResult scan;
        await using (var db = env.Db()) scan = await env.Sessions(db).ScanAsync(code, null);

        await using (var db = env.Db()) await Menu(env, db).SetAvailabilityAsync(barista, latte, false);

        await using (var db = env.Db())
        {
            var ex = await Assert.ThrowsAsync<DomainException>(() =>
                env.Sessions(db).PlaceOrderAsync(scan.SessionToken, new[] { new OrderRequestLine(latte, 1) }));
            Assert.Equal(DomainErrors.MenuItemUnavailable, ex.Code);
        }
        await using (var db = env.Db()) Assert.Contains(await db.AuditLogs.Select(a => a.Action).ToListAsync(), a => a == AuditActions.MenuAvailabilityChange);
    }

    [Fact]
    public async Task Invalid_values_and_unknown_items_are_rejected()
    {
        using var env = await Env.CreateAsync();
        var manager = await env.UserIdAsync(UserRole.Manager);
        await using var db = env.Db();
        var svc = Menu(env, db);

        Assert.Equal(DomainErrors.Validation, (await Assert.ThrowsAsync<DomainException>(() => svc.CreateAsync(manager, "Free", "Y", 0m, 1))).Code);
        Assert.Equal(DomainErrors.Validation, (await Assert.ThrowsAsync<DomainException>(() => svc.CreateAsync(manager, " ", "Y", 1m, 1))).Code);
        await Assert.ThrowsAsync<NotFoundException>(() => svc.ChangePriceAsync(manager, Guid.NewGuid(), 1m));
        await Assert.ThrowsAsync<NotFoundException>(() => svc.SetAvailabilityAsync(manager, Guid.NewGuid(), false));
    }
}

public class TableAdminTests
{
    private static TableAdminService Tables(Env env, CafeDbContext db) =>
        new TableAdminService(new TableRepository(db), new UserRepository(db), env.Tokens, db, db, env.Clock);

    [Fact]
    public async Task Manager_adds_a_table_with_the_next_number_and_a_fresh_qr_slug()
    {
        using var env = await Env.CreateAsync();
        var manager = await env.UserIdAsync(UserRole.Manager);
        CreatedTable created;
        await using (var db = env.Db()) created = await Tables(env, db).CreateAsync(manager, "Garden", null);

        Assert.Equal(13, created.TableNumber);
        Assert.Matches("^[a-z0-9]{12}$", created.TableCode);
        await using var check = env.Db();
        Assert.Equal(13, await check.Tables.CountAsync());
        Assert.Equal(TableStatus.Available, (await check.Tables.SingleAsync(t => t.Id == created.Id)).Status);
        Assert.Contains(await check.AuditLogs.Select(a => a.Action).ToListAsync(), a => a == AuditActions.TableCreate);
    }

    [Fact]
    public async Task Duplicate_numbers_and_missing_permissions_are_refused()
    {
        using var env = await Env.CreateAsync();
        var manager = await env.UserIdAsync(UserRole.Manager);
        var staff = await env.UserIdAsync(UserRole.Staff);

        await using (var db = env.Db())
            Assert.Equal(DomainErrors.Forbidden, (await Assert.ThrowsAsync<DomainException>(() => Tables(env, db).CreateAsync(staff, "Hall", null))).Code);
        await using (var db = env.Db())
            await Assert.ThrowsAnyAsync<DbUpdateException>(() => Tables(env, db).CreateAsync(manager, "Hall", 1));
    }

    [Fact]
    public async Task Staff_assignment_is_audited_validated_and_can_be_cleared()
    {
        using var env = await Env.CreateAsync();
        var manager = await env.UserIdAsync(UserRole.Manager);
        var barista = await env.UserIdAsync(UserRole.Barista);
        Guid lina;
        await using (var db = env.Db()) lina = (await db.Users.FirstAsync(u => u.Name.StartsWith("Lina"))).Id;
        var tableId = await env.TableIdAsync(1);

        await using (var db = env.Db()) await Tables(env, db).AssignStaffAsync(manager, tableId, lina);
        await using (var db = env.Db())
        {
            Assert.Equal(lina, (await db.Tables.SingleAsync(t => t.Id == tableId)).AssignedStaffId);
            Assert.Contains(await db.AuditLogs.Select(a => a.Action).ToListAsync(), a => a == AuditActions.TableAssignStaff);
        }

        await using (var db = env.Db())
            Assert.Equal(DomainErrors.Validation, (await Assert.ThrowsAsync<DomainException>(() => Tables(env, db).AssignStaffAsync(manager, tableId, barista))).Code);

        await using (var db = env.Db()) await Tables(env, db).AssignStaffAsync(manager, tableId, null);
        await using (var db = env.Db()) Assert.Null((await db.Tables.SingleAsync(t => t.Id == tableId)).AssignedStaffId);
    }
}

public class UserAdminTests
{
    private readonly Pbkdf2PasswordHasher _hasher = new(1000);

    private UserAdminService Users(Env env, CafeDbContext db) => new UserAdminService(db, _hasher, env.Clock);

    private Authenticator Auth(Env env, CafeDbContext db) =>
        new Authenticator(db, _hasher, env.Clock, new AuthenticatorOptions { MaxFailedAttempts = 3, Lockout = TimeSpan.FromMinutes(15) });

    [Fact]
    public async Task Manager_creates_a_user_who_can_log_in_and_nothing_secret_is_audited()
    {
        using var env = await Env.CreateAsync();
        var manager = await env.UserIdAsync(UserRole.Manager);
        CreatedUser created;
        await using (var db = env.Db()) created = await Users(env, db).CreateAsync(manager, "Omar Barista", UserRole.Barista, "Omar", "Strong-Password-42");

        Assert.Equal("omar", created.Username);
        await using var check = env.Db();
        var login = await Auth(env, check).LoginAsync("OMAR", "Strong-Password-42");
        Assert.Equal(created.Id, login.User!.Id);
        Assert.Equal(UserRole.Barista, login.User.Role);

        var log = await check.AuditLogs.SingleAsync(a => a.Action == AuditActions.UserCreate);
        Assert.DoesNotContain("Strong-Password-42", log.Details);
        Assert.DoesNotContain("pbkdf2", log.Details);
    }

    [Fact]
    public async Task Duplicates_weak_passwords_bad_usernames_and_non_managers_are_refused()
    {
        using var env = await Env.CreateAsync();
        var manager = await env.UserIdAsync(UserRole.Manager);
        var staff = await env.UserIdAsync(UserRole.Staff);
        await using (var db = env.Db()) await Users(env, db).CreateAsync(manager, "Omar", UserRole.Staff, "omar", "Strong-Password-42");

        await using var db2 = env.Db();
        var svc = Users(env, db2);
        Assert.Equal(DomainErrors.Duplicate, (await Assert.ThrowsAsync<DomainException>(() => svc.CreateAsync(manager, "Other", UserRole.Staff, "OMAR", "Strong-Password-42"))).Code);
        Assert.Equal(DomainErrors.Validation, (await Assert.ThrowsAsync<DomainException>(() => svc.CreateAsync(manager, "Weak", UserRole.Staff, "weak1", "short"))).Code);
        Assert.Equal(DomainErrors.Validation, (await Assert.ThrowsAsync<DomainException>(() => svc.CreateAsync(manager, "Bad", UserRole.Staff, "bad name!", "Strong-Password-42"))).Code);
        Assert.Equal(DomainErrors.Forbidden, (await Assert.ThrowsAsync<DomainException>(() => svc.CreateAsync(staff, "Nope", UserRole.Staff, "nope1", "Strong-Password-42"))).Code);
    }

    [Fact]
    public async Task Role_changes_and_deactivation_are_audited_and_a_manager_cannot_lock_themselves_out()
    {
        using var env = await Env.CreateAsync();
        var manager = await env.UserIdAsync(UserRole.Manager);
        var barista = await env.UserIdAsync(UserRole.Barista);

        await using (var db = env.Db()) await Users(env, db).ChangeRoleAsync(manager, barista, UserRole.Staff);
        await using (var db = env.Db()) await Users(env, db).SetActiveAsync(manager, barista, false);

        await using (var db = env.Db())
        {
            var user = await db.Users.SingleAsync(u => u.Id == barista);
            Assert.Equal(UserRole.Staff, user.Role);
            Assert.False(user.IsActive);
            var actions = await db.AuditLogs.Select(a => a.Action).ToListAsync();
            Assert.Contains(AuditActions.UserRoleChange, actions);
            Assert.Contains(AuditActions.UserActivationChange, actions);
        }

        await using (var db = env.Db())
        {
            Assert.Equal(DomainErrors.Forbidden, (await Assert.ThrowsAsync<DomainException>(() => Users(env, db).ChangeRoleAsync(manager, manager, UserRole.Staff))).Code);
            Assert.Equal(DomainErrors.Forbidden, (await Assert.ThrowsAsync<DomainException>(() => Users(env, db).SetActiveAsync(manager, manager, false))).Code);
        }
    }

    [Fact]
    public async Task Resetting_a_password_replaces_it_clears_the_lockout_and_is_audited()
    {
        using var env = await Env.CreateAsync();
        var manager = await env.UserIdAsync(UserRole.Manager);
        CreatedUser created;
        await using (var db = env.Db()) created = await Users(env, db).CreateAsync(manager, "Omar", UserRole.Staff, "omar", "Old-Password-1234");
        await using (var db = env.Db())
        {
            var auth = Auth(env, db);
            for (var i = 0; i < 3; i++) await auth.LoginAsync("omar", "wrong-password");
            Assert.True((await auth.LoginAsync("omar", "Old-Password-1234")).LockedOut);
        }

        await using (var db = env.Db()) await Users(env, db).ResetPasswordAsync(manager, created.Id, "New-Password-5678");

        await using var check = env.Db();
        var auth2 = Auth(env, check);
        Assert.Null((await auth2.LoginAsync("omar", "Old-Password-1234")).User);
        Assert.NotNull((await auth2.LoginAsync("omar", "New-Password-5678")).User);
        Assert.Contains(await check.AuditLogs.Select(a => a.Action).ToListAsync(), a => a == AuditActions.UserPasswordReset);
    }

    [Fact]
    public async Task Resetting_the_password_of_a_user_without_a_login_is_not_found()
    {
        using var env = await Env.CreateAsync(); // seeded users have no credentials in this fixture
        var manager = await env.UserIdAsync(UserRole.Manager);
        var staff = await env.UserIdAsync(UserRole.Staff);
        await using var db = env.Db();
        await Assert.ThrowsAsync<NotFoundException>(() => Users(env, db).ResetPasswordAsync(manager, staff, "New-Password-5678"));
    }
}

public class AnalyticsServiceTests
{
    private static OrderWorkflowServiceHelper Flow(Env env) => new(env);

    /// <summary>Small helper: runs a whole paid cash order on a table, with realistic gaps between the steps.</summary>
    private sealed class OrderWorkflowServiceHelper
    {
        private readonly Env _env;
        public OrderWorkflowServiceHelper(Env env) => _env = env;

        public async Task PaidCashOrderAsync(int tableNumber, params (string Name, int Quantity)[] lines)
        {
            var code = await _env.TableCodeAsync(tableNumber);
            var tableId = await _env.TableIdAsync(tableNumber);
            var barista = await _env.UserIdByNameAsync("Bassam");
            var staff = await _env.UserIdByNameAsync("Sami");
            ScanResult scan;
            await using (var db = _env.Db()) scan = await _env.Sessions(db).ScanAsync(code, null);

            var requested = new List<OrderRequestLine>();
            foreach (var (name, quantity) in lines) requested.Add(new OrderRequestLine(await _env.MenuIdAsync(name), quantity));
            Guid orderId;
            await using (var db = _env.Db()) orderId = await _env.Sessions(db).PlaceOrderAsync(scan.SessionToken, requested);

            _env.Clock.Advance(TimeSpan.FromMinutes(2));
            await using (var db = _env.Db())
                await new OrderWorkflowService(new TableRepository(db), new UserRepository(db), db, _env.Clock).StartPreparingAsync(orderId, barista);
            _env.Clock.Advance(TimeSpan.FromMinutes(3));
            await using (var db = _env.Db())
                await new OrderWorkflowService(new TableRepository(db), new UserRepository(db), db, _env.Clock).MarkReadyAsync(orderId, barista);
            _env.Clock.Advance(TimeSpan.FromMinutes(1));
            await using (var db = _env.Db())
                await new OrderWorkflowService(new TableRepository(db), new UserRepository(db), db, _env.Clock).MarkServedAsync(orderId, staff);

            await using (var db = _env.Db()) await _env.Sessions(db).RequestBillAsync(scan.SessionToken);
            await using (var db = _env.Db()) await _env.Sessions(db).ChoosePaymentMethodAsync(scan.SessionToken, PaymentMethod.Cash);
            await using (var db = _env.Db()) await _env.Sessions(db).ConfirmCashAsync(tableId, staff);
        }
    }

    [Fact]
    public async Task The_report_reflects_real_persisted_activity()
    {
        using var env = await Env.CreateAsync();
        await Flow(env).PaidCashOrderAsync(1, ("Latte", 2), ("Chocolate Cake", 1));   // 8.750 + 0.875 + 1.540 = 11.165
        await Flow(env).PaidCashOrderAsync(2, ("Latte", 1));                           // 2.750 + 0.275 + 0.484 = 3.509

        var day = DateRange.LocalDate(env.Clock.GetUtcNow(), TimeZoneInfo.Utc);
        var (fromUtc, toUtc) = DateRange.FromLocalDates(day, day, TimeZoneInfo.Utc);
        AnalyticsReport report;
        await using (var db = env.Db())
            report = await new AnalyticsService(db, env.Clock).GetReportAsync(new AnalyticsFilter(fromUtc, toUtc), TimeZoneInfo.Utc, TimeSpan.FromMinutes(5));

        Assert.Equal(14.674m, report.Revenue.Total);
        Assert.Equal(2, report.Revenue.PaidCount);
        Assert.Equal(14.674m, report.Revenue.ByMethod.Single(m => m.Method == PaymentMethod.Cash).Total);
        Assert.Equal(0m, report.Revenue.ByMethod.Single(m => m.Method == PaymentMethod.Visa).Total);

        Assert.Equal("Latte", report.TopItems[0].Name);
        Assert.Equal(3, report.TopItems[0].Quantity);
        Assert.Equal(8.250m, report.TopItems[0].Revenue);

        Assert.Equal(2, report.Timing.ServedCount);
        Assert.Equal(300d, report.Timing.AveragePrepSeconds);        // created -> ready: 2 + 3 minutes
        Assert.Equal(60d, report.Timing.AverageServiceDelaySeconds); // ready -> served: 1 minute
        Assert.Equal(0, report.Timing.DelayedCount);
        Assert.Equal(2, report.Orders.Served);

        var sami = report.Staff.Single(s => s.Name.StartsWith("Sami"));
        Assert.Equal(2, sami.OrdersServed);
        Assert.Equal(2, sami.PaymentsConfirmed);
        Assert.Equal(14.674m, sami.AmountConfirmed);
        Assert.Equal(new[] { 1, 2 }, sami.TablesHandled.ToArray());
        Assert.Equal(2, report.Staff.Single(s => s.Name.StartsWith("Bassam")).OrdersPrepared);
    }

    [Fact]
    public async Task Filters_narrow_the_persisted_report()
    {
        using var env = await Env.CreateAsync();
        await Flow(env).PaidCashOrderAsync(1, ("Latte", 1));
        var day = DateRange.LocalDate(env.Clock.GetUtcNow(), TimeZoneInfo.Utc);
        var (fromUtc, toUtc) = DateRange.FromLocalDates(day, day, TimeZoneInfo.Utc);

        await using var db = env.Db();
        var service = new AnalyticsService(db, env.Clock);
        var visa = await service.GetReportAsync(new AnalyticsFilter(fromUtc, toUtc, Method: PaymentMethod.Visa), TimeZoneInfo.Utc, TimeSpan.FromMinutes(5));
        var tomorrow = DateRange.FromLocalDates(day.AddDays(1), day.AddDays(1), TimeZoneInfo.Utc);
        var later = await service.GetReportAsync(new AnalyticsFilter(tomorrow.FromUtc, tomorrow.ToUtc), TimeZoneInfo.Utc, TimeSpan.FromMinutes(5));

        Assert.Equal(0m, visa.Revenue.Total);
        Assert.Equal(0m, later.Revenue.Total);
        Assert.Empty(later.TopItems);
    }
}
