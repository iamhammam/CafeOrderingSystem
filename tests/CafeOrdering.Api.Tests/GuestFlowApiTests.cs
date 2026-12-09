using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;

namespace CafeOrdering.Api.Tests;

public class GuestFlowApiTests : IClassFixture<ApiFixture>
{
    private readonly TestApi _api;

    public GuestFlowApiTests(ApiFixture fixture) => _api = fixture.Api;

    private static JsonElement Row(ApiResult list, int tableNumber) =>
        list.Body.EnumerateArray().First(e => e.GetProperty("tableNumber").GetInt32() == tableNumber);

    [Fact]
    public async Task Full_flow_scan_order_serve_bill_cash_confirm_reset_and_next_guest()
    {
        var code = await _api.TableCode(1);
        var tableId = await _api.TableId(1);
        using var barista = await _api.StaffAsync("bassam");
        using var staff = await _api.StaffAsync("sami");

        // 1) QR scan -> brand-new session
        var (token, pin) = await _api.ScanAsync(1);
        Assert.Equal(43, token.Length);
        Assert.Equal(6, pin.Length);
        using var guest = _api.Client(sessionToken: token);

        // 2) order (the client sends only item ids and quantities)
        var latte = await _api.MenuId("Latte");
        var cake = await _api.MenuId("Chocolate Cake");
        var placed = await _api.PostAsync(guest, "/api/public/orders", new
        {
            lines = new object[] { new { menuItemId = latte, quantity = 2, notes = "oat milk" }, new { menuItemId = cake, quantity = 1 } }
        });
        Assert.Equal(200, placed.Http);
        var orderId = placed.Body.GetProperty("orderId").GetGuid();

        // 3) kitchen sees it
        var queue = await _api.GetAsync(barista, "/api/kitchen/orders");
        var mine = queue.Body.EnumerateArray().First(o => o.GetProperty("id").GetGuid() == orderId);
        Assert.Equal(1, mine.GetProperty("tableNumber").GetInt32());
        Assert.Equal("Pending", mine.GetProperty("status").GetString());
        Assert.Contains(mine.GetProperty("items").EnumerateArray(), i => i.GetProperty("notes").GetString() == "oat milk");

        // 4) barista prepares, staff serves
        await _api.ServeAsync(orderId);
        var view = await _api.GetAsync(guest, "/api/public/session");
        Assert.Equal("Served", view.Body.GetProperty("orders")[0].GetProperty("status").GetString());

        // 5) bill (server-side maths) and cash
        var bill = await _api.PostAsync(guest, "/api/public/bill");
        Assert.Equal(200, bill.Http);
        Assert.Equal(11.165m, bill.Body.GetProperty("total").GetDecimal());
        Assert.Equal(200, (await _api.PostAsync(guest, "/api/public/payment/method", new { method = "Cash" })).Http);

        // the guest can not close the table; staff can not reset before confirming the money
        var early = await _api.PostAsync(staff, $"/api/floor/tables/{tableId}/complete-reset");
        Assert.Equal(409, early.Http);
        Assert.Equal("payment_not_settled", early.Code);

        // 6) staff confirms cash -> table is Closed and waiting for reset
        Assert.Equal(204, (await _api.PostAsync(staff, $"/api/floor/tables/{tableId}/confirm-cash")).Http);
        var afterPay = await _api.GetAsync(guest, "/api/public/session");
        Assert.Equal("Paid", afterPay.Body.GetProperty("invoice").GetProperty("status").GetString());
        var board = await _api.GetAsync(staff, "/api/floor/tables");
        Assert.Equal("Closed", Row(board, 1).GetProperty("status").GetString());

        // 7) complete & reset -> old token is dead, next guest gets a fresh session
        Assert.Equal(204, (await _api.PostAsync(staff, $"/api/floor/tables/{tableId}/complete-reset")).Http);
        Assert.Equal(404, (await _api.GetAsync(guest, "/api/public/session")).Http);
        Assert.Equal(404, (await _api.PostAsync(guest, "/api/public/bill")).Http);
        var (nextToken, nextPin) = await _api.ScanAsync(1);
        Assert.NotEqual(token, nextToken);
        Assert.NotEqual(pin, nextPin);

        // 8) the money movements were audited with the actor
        var actions = await _api.WithDb(db => db.AuditLogs.Select(a => a.Action).ToListAsync());
        Assert.Contains("Payment.Confirm", actions);
        Assert.Contains("Table.Reset", actions);
    }

    [Fact]
    public async Task The_menu_is_public_and_carries_no_internal_data()
    {
        using var anon = _api.Client();
        var menu = await _api.GetAsync(anon, "/api/public/menu");
        Assert.Equal(200, menu.Http);
        Assert.True(menu.Body.GetArrayLength() >= 20);
        var first = menu.Body[0];
        Assert.True(first.TryGetProperty("price", out _));
        Assert.True(first.TryGetProperty("isAvailable", out _));
    }

    [Fact]
    public async Task A_second_scan_of_an_occupied_table_is_refused_and_unknown_codes_are_404()
    {
        var code = await _api.TableCode(2);
        await _api.ScanAsync(2);
        using var other = _api.Client();

        var second = await _api.PostAsync(other, $"/api/public/tables/{code}/scan");
        Assert.Equal(409, second.Http);
        Assert.Equal("table_not_available", second.Code);

        Assert.Equal(404, (await _api.PostAsync(other, "/api/public/tables/doesnotexist1/scan")).Http);
    }

    [Fact]
    public async Task Session_endpoints_demand_a_valid_session_token()
    {
        await _api.ScanAsync(3);
        using var none = _api.Client();
        Assert.Equal(401, (await _api.GetAsync(none, "/api/public/session")).Http);
        Assert.Equal(401, (await _api.PostAsync(none, "/api/public/bill")).Http);

        using var bogus = _api.Client(sessionToken: "this-token-does-not-exist-0123456789abcdef");
        Assert.Equal(404, (await _api.GetAsync(bogus, "/api/public/session")).Http);

        using var oversized = _api.Client(sessionToken: new string('x', 200));
        Assert.Equal(401, (await _api.GetAsync(oversized, "/api/public/session")).Http);
    }

    [Fact]
    public async Task The_server_prices_everything_and_validates_every_order()
    {
        var (token, _) = await _api.ScanAsync(4);
        using var guest = _api.Client(sessionToken: token);
        var latte = await _api.MenuId("Latte");

        // Extra fields (price/total) are ignored: the price comes from the database.
        var tampered = await _api.PostAsync(guest, "/api/public/orders", new
        {
            lines = new object[] { new { menuItemId = latte, quantity = 1, unitPrice = 0.001m, total = 0m } }
        });
        Assert.Equal(200, tampered.Http);
        var bill = await _api.PostAsync(guest, "/api/public/bill");
        Assert.Equal(3.509m, bill.Body.GetProperty("total").GetDecimal()); // 2.750 + 0.275 + 0.484
        await _api.PostAsync(guest, "/api/public/bill/reopen");

        async Task<ApiResult> Order(params object[] lines) => await _api.PostAsync(guest, "/api/public/orders", new { lines });

        Assert.Equal(400, (await Order(new { menuItemId = latte, quantity = 0 })).Http);
        Assert.Equal(400, (await Order(new { menuItemId = latte, quantity = 21 })).Http);
        Assert.Equal(400, (await Order()).Http);
        Assert.Equal(400, (await Order(new { menuItemId = latte, quantity = 1, notes = new string('x', 201) })).Http);
        Assert.Equal(404, (await Order(new { menuItemId = Guid.NewGuid(), quantity = 1 })).Http);
        Assert.Equal(400, (await Order(Enumerable.Range(0, 31).Select(_ => (object)new { menuItemId = latte, quantity = 1 }).ToArray())).Http);

        var view = await _api.GetAsync(guest, "/api/public/session");
        Assert.Equal(1, view.Body.GetProperty("orders").GetArrayLength()); // none of the invalid orders were stored
    }

    [Fact]
    public async Task Service_requests_reach_staff_and_follow_their_lifecycle()
    {
        var (token, _) = await _api.ScanAsync(5);
        using var guest = _api.Client(sessionToken: token);
        using var staff = await _api.StaffAsync("sami");
        using var barista = await _api.StaffAsync("bassam");

        var created = await _api.PostAsync(guest, "/api/public/service-requests", new { type = "Water" });
        Assert.Equal(200, created.Http);
        var requestId = created.Body.GetProperty("requestId").GetGuid();

        var duplicate = await _api.PostAsync(guest, "/api/public/service-requests", new { type = "Water" });
        Assert.Equal(409, duplicate.Http);
        Assert.Equal("duplicate_service_request", duplicate.Code);
        Assert.Equal(400, (await _api.PostAsync(guest, "/api/public/service-requests", new { type = "Other" })).Http); // needs a note
        Assert.Equal(400, (await _api.PostAsync(guest, "/api/public/service-requests", new { type = "Bogus" })).Http);

        var board = await _api.GetAsync(staff, "/api/floor/service-requests");
        Assert.Contains(board.Body.EnumerateArray(), r => r.GetProperty("id").GetGuid() == requestId && r.GetProperty("tableNumber").GetInt32() == 5);

        Assert.Equal(403, (await _api.PostAsync(barista, $"/api/floor/service-requests/{requestId}/acknowledge")).Http);
        Assert.Equal(204, (await _api.PostAsync(staff, $"/api/floor/service-requests/{requestId}/acknowledge")).Http);
        Assert.Equal(204, (await _api.PostAsync(staff, $"/api/floor/service-requests/{requestId}/resolve")).Http);

        var view = await _api.GetAsync(guest, "/api/public/session");
        Assert.Equal("Resolved", view.Body.GetProperty("serviceRequests")[0].GetProperty("status").GetString());
    }

    [Fact]
    public async Task A_companion_joins_with_the_pin_and_only_with_the_pin()
    {
        var code = await _api.TableCode(6);
        var (token, pin) = await _api.ScanAsync(6);
        using var companion = _api.Client();

        var ok = await _api.PostAsync(companion, $"/api/public/tables/{code}/join", new { pin });
        Assert.Equal(200, ok.Http);
        Assert.Equal(token, ok.Body.GetProperty("sessionToken").GetString());

        var wrongPin = pin == "000000" ? "111111" : "000000";
        var wrong = await _api.PostAsync(companion, $"/api/public/tables/{code}/join", new { pin = wrongPin });
        Assert.Equal(403, wrong.Http);
        Assert.Equal("forbidden", wrong.Code);

        var freeTable = await _api.TableCode(10); // nobody sits there
        Assert.Equal(403, (await _api.PostAsync(companion, $"/api/public/tables/{freeTable}/join", new { pin = "123456" })).Http);
    }

    [Fact]
    public async Task Billing_rules_hold_over_http()
    {
        var tableId = await _api.TableId(7);
        var (token, _) = await _api.ScanAsync(7);
        using var guest = _api.Client(sessionToken: token);
        using var staff = await _api.StaffAsync("sami");

        var empty = await _api.PostAsync(guest, "/api/public/bill");
        Assert.Equal(409, empty.Http);
        Assert.Equal("no_billable_orders", empty.Code);

        await _api.OrderAsync(token, ("Espresso", 1));
        var reset = await _api.PostAsync(staff, $"/api/floor/tables/{tableId}/complete-reset");
        Assert.Equal("payment_not_settled", reset.Code);
        var abandon = await _api.PostAsync(staff, $"/api/floor/tables/{tableId}/abandon");
        Assert.Equal(409, abandon.Http);
        Assert.Equal("unpaid_orders_exist", abandon.Code);

        // while the bill is open, new orders are refused until the guest re-opens ordering
        Assert.Equal(200, (await _api.PostAsync(guest, "/api/public/bill")).Http);
        var blocked = await _api.PostAsync(guest, "/api/public/orders", new { lines = new[] { new { menuItemId = await _api.MenuId("Latte"), quantity = 1 } } });
        Assert.Equal(409, blocked.Http);
        Assert.Equal("session_not_active", blocked.Code);
        Assert.Equal(204, (await _api.PostAsync(guest, "/api/public/bill/reopen")).Http);
        Assert.NotEqual(Guid.Empty, await _api.OrderAsync(token, ("Latte", 1))); // ordering works again
    }

    [Fact]
    public async Task Cliq_shows_transfer_details_and_waits_for_staff_verification()
    {
        var tableId = await _api.TableId(8);
        var (token, _) = await _api.ScanAsync(8);
        using var guest = _api.Client(sessionToken: token);
        using var staff = await _api.StaffAsync("sami");
        var order = await _api.OrderAsync(token, ("Espresso", 2));
        await _api.ServeAsync(order);
        var bill = await _api.PostAsync(guest, "/api/public/bill");

        var chosen = await _api.PostAsync(guest, "/api/public/payment/method", new { method = "CliQ" });
        Assert.Equal("PendingVerification", chosen.Body.GetProperty("status").GetString());

        var view = await _api.GetAsync(guest, "/api/public/session");
        var cliq = view.Body.GetProperty("cliQ");
        Assert.Equal("TESTALIAS", cliq.GetProperty("alias").GetString());
        Assert.Equal(bill.Body.GetProperty("total").GetDecimal(), cliq.GetProperty("amount").GetDecimal());
        Assert.StartsWith("T8-", cliq.GetProperty("reference").GetString());

        // rejected transfer: the table stays in billing and the guest may pay another way
        Assert.Equal(204, (await _api.PostAsync(staff, $"/api/floor/tables/{tableId}/reject-cliq", new { reason = "Transfer not received" })).Http);
        var failed = await _api.GetAsync(guest, "/api/public/session");
        Assert.Equal("Failed", failed.Body.GetProperty("invoice").GetProperty("status").GetString());

        Assert.Equal(200, (await _api.PostAsync(guest, "/api/public/payment/method", new { method = "CliQ" })).Http);
        Assert.Equal(204, (await _api.PostAsync(staff, $"/api/floor/tables/{tableId}/confirm-cliq", new { reference = "CLQ-0042" })).Http);
        var paid = await _api.GetAsync(guest, "/api/public/session");
        Assert.Equal("Paid", paid.Body.GetProperty("invoice").GetProperty("status").GetString());
    }

    [Fact]
    public async Task Baristas_can_not_settle_payments_or_reset_tables()
    {
        var tableId = await _api.TableId(9);
        var (token, _) = await _api.ScanAsync(9);
        using var guest = _api.Client(sessionToken: token);
        using var barista = await _api.StaffAsync("bassam");
        await _api.OrderAsync(token, ("Espresso", 1));
        await _api.PostAsync(guest, "/api/public/bill");
        await _api.PostAsync(guest, "/api/public/payment/method", new { method = "Cash" });

        Assert.Equal(403, (await _api.PostAsync(barista, $"/api/floor/tables/{tableId}/confirm-cash")).Http);
        Assert.Equal(403, (await _api.PostAsync(barista, $"/api/floor/tables/{tableId}/complete-reset")).Http);

        var view = await _api.GetAsync(guest, "/api/public/session");
        Assert.Equal("Unpaid", view.Body.GetProperty("invoice").GetProperty("status").GetString());
    }

    [Fact]
    public async Task Guests_can_not_call_staff_endpoints_with_their_session_token()
    {
        var tableId = await _api.TableId(11);
        var (token, _) = await _api.ScanAsync(11);
        using var guest = _api.Client(sessionToken: token);

        Assert.Equal(401, (await _api.PostAsync(guest, $"/api/floor/tables/{tableId}/confirm-cash")).Http);
        Assert.Equal(401, (await _api.PostAsync(guest, $"/api/floor/tables/{tableId}/complete-reset")).Http);
        Assert.Equal(401, (await _api.GetAsync(guest, "/api/floor/tables")).Http);
    }
}
