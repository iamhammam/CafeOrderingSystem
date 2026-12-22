using System.Text.Json;

namespace CafeOrdering.Api.Tests;

public class ManagerAdminApiTests : IClassFixture<ApiFixture>
{
    private readonly TestApi _api;

    public ManagerAdminApiTests(ApiFixture fixture) => _api = fixture.Api;

    /// <summary>Scan, order, serve, bill, choose cash, staff confirms. Returns the invoice total.</summary>
    private async Task<decimal> PaidCashAsync(int table, string item, int quantity)
    {
        var tableId = await _api.TableId(table);
        var (token, _) = await _api.ScanAsync(table);
        var order = await _api.OrderAsync(token, (item, quantity));
        await _api.ServeAsync(order);
        using var guest = _api.Client(sessionToken: token);
        var bill = await _api.PostAsync(guest, "/api/public/bill");
        await _api.PostAsync(guest, "/api/public/payment/method", new { method = "Cash" });
        using var staff = await _api.StaffAsync("sami");
        Assert.Equal(204, (await _api.PostAsync(staff, $"/api/floor/tables/{tableId}/confirm-cash")).Http);
        return bill.Body.GetProperty("total").GetDecimal();
    }

    // ------------------------------------------------------------------ analytics

    [Fact]
    public async Task Analytics_validates_its_inputs_and_is_manager_only()
    {
        using var manager = await _api.StaffAsync("manager");
        using var staff = await _api.StaffAsync("sami");
        using var barista = await _api.StaffAsync("bassam");
        using var anonymous = _api.Client();

        var backwards = await _api.GetAsync(manager, "/api/manager/analytics?from=2026-12-10&to=2026-12-01");
        Assert.Equal(400, backwards.Http);
        Assert.Equal("validation_failed", backwards.Code);
        Assert.Equal(400, (await _api.GetAsync(manager, "/api/manager/analytics?from=2026-01-01&to=2026-12-01")).Http); // longer than 93 days
        Assert.Equal(400, (await _api.GetAsync(manager, "/api/manager/analytics?method=Bitcoin")).Http);
        Assert.Equal(400, (await _api.GetAsync(manager, "/api/manager/analytics?from=not-a-date")).Http);

        var week = await _api.GetAsync(manager, "/api/manager/analytics?from=2026-12-01&to=2026-12-07");
        Assert.Equal(200, week.Http);
        Assert.Equal(7, week.Body.GetProperty("report").GetProperty("daily").GetArrayLength());

        Assert.Equal(403, (await _api.GetAsync(staff, "/api/manager/analytics")).Http);
        Assert.Equal(403, (await _api.GetAsync(barista, "/api/manager/analytics")).Http);
        Assert.Equal(401, (await _api.GetAsync(anonymous, "/api/manager/analytics")).Http);
    }

    // ------------------------------------------------------------------ audit log

    [Fact]
    public async Task The_audit_log_lists_sensitive_actions_with_actor_names_filters_and_paging()
    {
        await PaidCashAsync(5, "Espresso", 1);
        var tableId = await _api.TableId(5);
        using var staff = await _api.StaffAsync("sami");
        Assert.Equal(204, (await _api.PostAsync(staff, $"/api/floor/tables/{tableId}/complete-reset")).Http);
        using var manager = await _api.StaffAsync("manager");

        var all = await _api.GetAsync(manager, "/api/manager/audit");
        Assert.Equal(200, all.Http);
        Assert.True(all.Body.GetProperty("total").GetInt32() >= 2);
        var times = all.Body.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("createdAt").GetDateTimeOffset()).ToList();
        Assert.Equal(times.OrderByDescending(t => t).ToList(), times); // newest first

        var confirms = await _api.GetAsync(manager, "/api/manager/audit?action=Payment.Confirm");
        Assert.All(confirms.Body.GetProperty("items").EnumerateArray(), i => Assert.Equal("Payment.Confirm", i.GetProperty("action").GetString()));
        var first = confirms.Body.GetProperty("items")[0];
        Assert.Equal("Sami Nasser", first.GetProperty("actorName").GetString());
        Assert.Equal("Invoice", first.GetProperty("entityType").GetString());

        var sami = await _api.UserId("Sami");
        var bySami = await _api.GetAsync(manager, $"/api/manager/audit?actorId={sami}");
        Assert.All(bySami.Body.GetProperty("items").EnumerateArray(), i => Assert.Equal(sami, i.GetProperty("actorId").GetGuid()));

        var resets = await _api.GetAsync(manager, "/api/manager/audit?entityType=Table&action=Table.Reset");
        Assert.True(resets.Body.GetProperty("total").GetInt32() >= 1);

        var pageTwo = await _api.GetAsync(manager, "/api/manager/audit?pageSize=1&page=2");
        Assert.Equal(1, pageTwo.Body.GetProperty("items").GetArrayLength());
        Assert.Equal(2, pageTwo.Body.GetProperty("page").GetInt32());

        var huge = await _api.GetAsync(manager, "/api/manager/audit?pageSize=100000");
        Assert.Equal(100, huge.Body.GetProperty("pageSize").GetInt32());

        var longAgo = await _api.GetAsync(manager, "/api/manager/audit?from=2000-01-01&to=2000-01-02");
        Assert.Equal(0, longAgo.Body.GetProperty("total").GetInt32());
        Assert.Equal(400, (await _api.GetAsync(manager, "/api/manager/audit?from=2026-12-10&to=2026-12-01")).Http);

        var actions = await _api.GetAsync(manager, "/api/manager/audit/actions");
        var names = actions.Body.EnumerateArray().Select(a => a.GetString()).ToList();
        Assert.Contains("Table.Reset", names);
        Assert.Contains("Payment.Confirm", names);
        Assert.Contains("User.Create", names);
    }

    [Fact]
    public async Task The_audit_log_is_manager_only()
    {
        using var staff = await _api.StaffAsync("sami");
        using var anonymous = _api.Client();
        Assert.Equal(403, (await _api.GetAsync(staff, "/api/manager/audit")).Http);
        Assert.Equal(401, (await _api.GetAsync(anonymous, "/api/manager/audit")).Http);
    }

    // ------------------------------------------------------------------ menu

    [Fact]
    public async Task Menu_management_create_reprice_and_availability_flow_through_to_guests()
    {
        using var manager = await _api.StaffAsync("manager");
        using var barista = await _api.StaffAsync("bassam");
        using var staff = await _api.StaffAsync("sami");
        using var anonymous = _api.Client();

        var created = await _api.PostAsync(manager, "/api/manager/menu", new { name = "Affogato", category = "Dessert", price = 3.5m, prepTimeMinutes = 4 });
        Assert.Equal(200, created.Http);
        var id = created.Body.GetProperty("id").GetGuid();

        var menu = await _api.GetAsync(anonymous, "/api/public/menu");
        var item = menu.Body.EnumerateArray().First(m => m.GetProperty("id").GetGuid() == id);
        Assert.Equal(3.5m, item.GetProperty("price").GetDecimal());

        Assert.Equal(204, (await _api.PostAsync(manager, $"/api/manager/menu/{id}/price", new { price = 3.75m })).Http);
        var repriced = (await _api.GetAsync(anonymous, "/api/public/menu")).Body.EnumerateArray().First(m => m.GetProperty("id").GetGuid() == id);
        Assert.Equal(3.75m, repriced.GetProperty("price").GetDecimal());

        // the barista marks it out of stock: guests can no longer order it
        Assert.Equal(204, (await _api.PostAsync(barista, $"/api/kitchen/menu/{id}/availability", new { isAvailable = false })).Http);
        var (token, _) = await _api.ScanAsync(6);
        using var guest = _api.Client(sessionToken: token);
        var blocked = await _api.PostAsync(guest, "/api/public/orders", new { lines = new[] { new { menuItemId = id, quantity = 1 } } });
        Assert.Equal(409, blocked.Http);
        Assert.Equal("menu_item_unavailable", blocked.Code);

        Assert.Equal(204, (await _api.PostAsync(staff, $"/api/kitchen/menu/{id}/availability", new { isAvailable = true })).Http);
        Assert.Equal(200, (await _api.PostAsync(guest, "/api/public/orders", new { lines = new[] { new { menuItemId = id, quantity = 1 } } })).Http);

        var logs = await _api.GetAsync(manager, "/api/manager/audit?entityType=MenuItem");
        var actions = logs.Body.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("action").GetString()).ToList();
        Assert.Contains("MenuItem.Create", actions);
        Assert.Contains("MenuItem.PriceChange", actions);
        Assert.Contains("MenuItem.AvailabilityChange", actions);
    }

    [Fact]
    public async Task Menu_management_validates_input_and_enforces_roles()
    {
        using var manager = await _api.StaffAsync("manager");
        using var barista = await _api.StaffAsync("bassam");
        using var staff = await _api.StaffAsync("sami");
        var latte = await _api.MenuId("Latte");

        Assert.Equal(400, (await _api.PostAsync(manager, "/api/manager/menu", new { name = "Free", category = "X", price = 0m, prepTimeMinutes = 1 })).Http);
        Assert.Equal(400, (await _api.PostAsync(manager, "/api/manager/menu", new { name = "", category = "X", price = 1m, prepTimeMinutes = 1 })).Http);
        Assert.Equal(400, (await _api.PostAsync(manager, "/api/manager/menu", new { name = "Precise", category = "X", price = 1.2345m, prepTimeMinutes = 1 })).Http);
        Assert.Equal(404, (await _api.PostAsync(manager, $"/api/manager/menu/{Guid.NewGuid()}/price", new { price = 1m })).Http);

        Assert.Equal(403, (await _api.PostAsync(barista, $"/api/manager/menu/{latte}/price", new { price = 9m })).Http);
        Assert.Equal(403, (await _api.PostAsync(staff, "/api/manager/menu", new { name = "X", category = "Y", price = 1m, prepTimeMinutes = 1 })).Http);
        Assert.Equal(403, (await _api.PostAsync(staff, $"/api/manager/menu/{latte}/availability", new { isAvailable = false })).Http); // staff use the kitchen endpoint
        Assert.Equal(200, (await _api.GetAsync(barista, "/api/kitchen/menu")).Http);
        Assert.Equal(403, (await _api.GetAsync(barista, "/api/manager/menu")).Http);
    }

    // ------------------------------------------------------------------ tables

    [Fact]
    public async Task Tables_can_be_added_listed_and_assigned_to_staff()
    {
        using var manager = await _api.StaffAsync("manager");
        using var staff = await _api.StaffAsync("sami");
        var lina = await _api.UserId("Lina");
        var barista = await _api.UserId("Bassam");

        var created = await _api.PostAsync(manager, "/api/manager/tables", new { zone = "Garden" });
        Assert.Equal(200, created.Http);
        Assert.Equal(13, created.Body.GetProperty("tableNumber").GetInt32());
        var tableId = created.Body.GetProperty("id").GetGuid();
        var code = created.Body.GetProperty("tableCode").GetString()!;
        Assert.Matches("^[a-z0-9]{12}$", code);

        var qr = await _api.GetAsync(manager, "/api/manager/tables/qr");
        Assert.Contains(qr.Body.EnumerateArray(), r => r.GetProperty("tableCode").GetString() == code);

        Assert.Equal(204, (await _api.PostAsync(manager, $"/api/manager/tables/{tableId}/assign-staff", new { staffId = lina })).Http);
        var list = await _api.GetAsync(manager, "/api/manager/tables");
        var row = list.Body.EnumerateArray().First(t => t.GetProperty("id").GetGuid() == tableId);
        Assert.Equal("Lina Khoury", row.GetProperty("assignedStaffName").GetString());
        Assert.Equal("Garden", row.GetProperty("zone").GetString());

        Assert.Equal(400, (await _api.PostAsync(manager, $"/api/manager/tables/{tableId}/assign-staff", new { staffId = barista })).Http);
        Assert.Equal(204, (await _api.PostAsync(manager, $"/api/manager/tables/{tableId}/assign-staff", new { staffId = (Guid?)null })).Http);

        Assert.Equal(409, (await _api.PostAsync(manager, "/api/manager/tables", new { zone = "Garden", number = 1 })).Http); // number taken
        Assert.Equal(400, (await _api.PostAsync(manager, "/api/manager/tables", new { zone = "" })).Http);
        Assert.Equal(403, (await _api.PostAsync(staff, "/api/manager/tables", new { zone = "Hall" })).Http);

        // the new table works like any other: a guest can scan it
        using var guest = _api.Client();
        Assert.Equal(200, (await _api.PostAsync(guest, $"/api/public/tables/{code}/scan")).Http);
    }

    // ------------------------------------------------------------------ users

    [Fact]
    public async Task User_management_create_login_role_change_deactivate_and_password_reset()
    {
        using var manager = await _api.StaffAsync("manager");
        using var anonymous = _api.Client();

        var created = await _api.PostAsync(manager, "/api/manager/users", new { name = "Omar Barista", role = "Barista", username = "omar", password = "Strong-Password-42" });
        Assert.Equal(200, created.Http);
        var omar = created.Body.GetProperty("id").GetGuid();
        Assert.Equal("omar", created.Body.GetProperty("username").GetString());

        var oldToken = await _api.LoginAsync("omar", "Strong-Password-42");
        using (var asBarista = _api.Client(oldToken))
            Assert.Equal(200, (await _api.GetAsync(asBarista, "/api/kitchen/orders")).Http);

        // a role change takes effect immediately: the old token is rejected, a new login has the new role
        Assert.Equal(204, (await _api.PostAsync(manager, $"/api/manager/users/{omar}/role", new { role = "Staff" })).Http);
        using (var stale = _api.Client(oldToken))
            Assert.Equal(401, (await _api.GetAsync(stale, "/api/kitchen/orders")).Http);
        using (var asStaff = await _api.StaffWithPasswordAsync("omar", "Strong-Password-42"))
            Assert.Equal(200, (await _api.GetAsync(asStaff, "/api/floor/tables")).Http);

        Assert.Equal(204, (await _api.PostAsync(manager, $"/api/manager/users/{omar}/password", new { password = "Another-Password-77" })).Http);
        Assert.Equal(401, (await _api.PostAsync(anonymous, "/api/auth/login", new { username = "omar", password = "Strong-Password-42" })).Http);
        Assert.Equal(200, (await _api.PostAsync(anonymous, "/api/auth/login", new { username = "omar", password = "Another-Password-77" })).Http);

        Assert.Equal(204, (await _api.PostAsync(manager, $"/api/manager/users/{omar}/active", new { isActive = false })).Http);
        Assert.Equal(401, (await _api.PostAsync(anonymous, "/api/auth/login", new { username = "omar", password = "Another-Password-77" })).Http);

        var list = await _api.GetAsync(manager, "/api/manager/users");
        var row = list.Body.EnumerateArray().First(u => u.GetProperty("id").GetGuid() == omar);
        Assert.Equal("Staff", row.GetProperty("role").GetString());
        Assert.False(row.GetProperty("isActive").GetBoolean());
        Assert.Equal("omar", row.GetProperty("username").GetString());

        var logs = await _api.GetAsync(manager, "/api/manager/audit?entityType=User");
        var details = logs.Body.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("details").ToString()).ToList();
        Assert.DoesNotContain(details, d => d.Contains("Strong-Password-42") || d.Contains("Another-Password-77") || d.Contains("pbkdf2"));
    }

    [Fact]
    public async Task User_management_validates_input_and_protects_the_manager()
    {
        using var manager = await _api.StaffAsync("manager");
        using var staff = await _api.StaffAsync("sami");
        var managerId = await _api.UserId("Mona");

        Assert.Equal(409, (await _api.PostAsync(manager, "/api/manager/users", new { name = "Dup", role = "Staff", username = "SAMI", password = "Strong-Password-42" })).Http);
        Assert.Equal(400, (await _api.PostAsync(manager, "/api/manager/users", new { name = "Weak", role = "Staff", username = "weak1", password = "short" })).Http);
        Assert.Equal(400, (await _api.PostAsync(manager, "/api/manager/users", new { name = "Bad", role = "Staff", username = "bad name!", password = "Strong-Password-42" })).Http);
        Assert.Equal(400, (await _api.PostAsync(manager, "/api/manager/users", new { name = "Role", role = "Boss", username = "boss1", password = "Strong-Password-42" })).Http);

        Assert.Equal(403, (await _api.PostAsync(manager, $"/api/manager/users/{managerId}/role", new { role = "Staff" })).Http);       // not your own role
        Assert.Equal(403, (await _api.PostAsync(manager, $"/api/manager/users/{managerId}/active", new { isActive = false })).Http); // not yourself
        Assert.Equal(404, (await _api.PostAsync(manager, $"/api/manager/users/{Guid.NewGuid()}/role", new { role = "Staff" })).Http);

        Assert.Equal(403, (await _api.GetAsync(staff, "/api/manager/users")).Http);
        Assert.Equal(403, (await _api.PostAsync(staff, "/api/manager/users", new { name = "X", role = "Staff", username = "xxxx1", password = "Strong-Password-42" })).Http);
    }

    // ------------------------------------------------------------------ floor table detail

    [Fact]
    public async Task The_floor_can_open_a_table_to_see_orders_invoice_and_requests()
    {
        var tableId = await _api.TableId(7);
        using var staff = await _api.StaffAsync("sami");
        using var barista = await _api.StaffAsync("bassam");

        var empty = await _api.GetAsync(staff, $"/api/floor/tables/{tableId}");
        Assert.Equal(200, empty.Http);
        Assert.Equal("Available", empty.Body.GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.Null, empty.Body.GetProperty("sessionStatus").ValueKind);

        var (token, _) = await _api.ScanAsync(7);
        await _api.OrderAsync(token, ("Latte", 2));
        using var guest = _api.Client(sessionToken: token);
        await _api.PostAsync(guest, "/api/public/service-requests", new { type = "Water" });
        await _api.PostAsync(guest, "/api/public/bill");

        var detail = await _api.GetAsync(staff, $"/api/floor/tables/{tableId}");
        Assert.Equal("Billing", detail.Body.GetProperty("status").GetString());
        Assert.Equal("PaymentRequested", detail.Body.GetProperty("sessionStatus").GetString());
        Assert.Equal(1, detail.Body.GetProperty("orders").GetArrayLength());
        Assert.Equal(1, detail.Body.GetProperty("serviceRequests").GetArrayLength());
        Assert.Equal(6, detail.Body.GetProperty("joinPin").GetString()!.Length);
        Assert.True(detail.Body.GetProperty("invoice").GetProperty("total").GetDecimal() > 0);

        Assert.Equal(403, (await _api.GetAsync(barista, $"/api/floor/tables/{tableId}")).Http);
        Assert.Equal(404, (await _api.GetAsync(staff, $"/api/floor/tables/{Guid.NewGuid()}")).Http);
    }
}
