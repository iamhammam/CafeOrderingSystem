using System.Text.Json;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;

namespace CafeOrdering.Api.Tests;

/// <summary>A SignalR client that records every event the server pushes.</summary>
public sealed class HubProbe : IAsyncDisposable
{
    private static readonly string[] EventNames =
    {
        "orderPlaced", "orderUpdated", "orderReady", "orderServed", "serviceRequested", "serviceRequestUpdated",
        "billRequested", "billReopened", "cashPaymentRequested", "cliqAwaitingVerification", "tablePaid",
        "paymentFailed", "invoiceUpdated", "tableStatusChanged", "sessionStarted", "tableReset", "sessionEnded"
    };

    private readonly List<(string Name, JsonElement Payload)> _messages = new();
    private readonly object _lock = new();

    public HubConnection Connection { get; }

    private HubProbe(HubConnection connection)
    {
        Connection = connection;
        foreach (var name in EventNames)
        {
            var captured = name;
            Connection.On<JsonElement>(captured, payload =>
            {
                lock (_lock) _messages.Add((captured, payload.Clone()));
            });
        }
    }

    public static async Task<HubProbe> ConnectAsync(TestApi api, string? jwt = null, string? sessionToken = null)
    {
        var query = sessionToken is null ? "" : "?sessionToken=" + Uri.EscapeDataString(sessionToken);
        var url = new Uri(api.Server.BaseAddress, "/hubs/cafe" + query);
        var connection = new HubConnectionBuilder()
            .WithUrl(url, options =>
            {
                options.Transports = HttpTransportType.LongPolling;
                options.HttpMessageHandlerFactory = _ => api.Server.CreateHandler();
                if (jwt is not null) options.AccessTokenProvider = () => Task.FromResult<string?>(jwt);
            })
            .Build();

        var probe = new HubProbe(connection);
        try { await connection.StartAsync(); }
        catch (Exception) { /* a refused connection is a legitimate outcome in some tests */ }
        await Task.Delay(300); // let the server finish adding the connection to its groups
        return probe;
    }

    public bool IsConnected => Connection.State == HubConnectionState.Connected;

    public bool Has(string name, Func<JsonElement, bool>? where = null)
    {
        lock (_lock) return _messages.Any(m => m.Name == name && (where is null || where(m.Payload)));
    }

    public async Task<JsonElement> WaitAsync(string name, Func<JsonElement, bool>? where = null, int timeoutMs = 6000)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (DateTime.UtcNow < deadline)
        {
            lock (_lock)
            {
                foreach (var m in _messages)
                    if (m.Name == name && (where is null || where(m.Payload))) return m.Payload;
            }
            await Task.Delay(50);
        }
        throw new TimeoutException($"No '{name}' event arrived within {timeoutMs} ms. Received: " +
                                   string.Join(", ", Snapshot().Select(m => m.Name)));
    }

    public async Task<bool> BecomesDisconnectedAsync(int timeoutMs = 4000)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (DateTime.UtcNow < deadline)
        {
            if (!IsConnected) return true;
            await Task.Delay(50);
        }
        return !IsConnected;
    }

    private List<(string Name, JsonElement Payload)> Snapshot()
    {
        lock (_lock) return _messages.ToList();
    }

    public async ValueTask DisposeAsync()
    {
        try { await Connection.DisposeAsync(); } catch (Exception) { /* already closed */ }
    }
}

public class RealtimeTests : IClassFixture<ApiFixture>
{
    private readonly TestApi _api;

    public RealtimeTests(ApiFixture fixture) => _api = fixture.Api;

    private static bool Table(JsonElement e, int number) =>
        e.TryGetProperty("tableNumber", out var n) && n.ValueKind == JsonValueKind.Number && n.GetInt32() == number;

    [Fact]
    public async Task The_kitchen_screen_gets_a_new_order_instantly()
    {
        await using var kitchen = await HubProbe.ConnectAsync(_api, await _api.LoginAsync("bassam"));
        Assert.True(kitchen.IsConnected);

        var (token, _) = await _api.ScanAsync(1);
        var orderId = await _api.OrderAsync(token, ("Latte", 1));

        var placed = await kitchen.WaitAsync("orderPlaced", e => e.GetProperty("orderId").GetGuid() == orderId);
        Assert.Equal(1, placed.GetProperty("tableNumber").GetInt32());
        Assert.Equal("Main Hall", placed.GetProperty("zone").GetString());
    }

    [Fact]
    public async Task Order_ready_alerts_only_the_assigned_staff_member_and_managers()
    {
        // table 2 is in the main hall: assigned to Sami. Lina works the terrace.
        await using var sami = await HubProbe.ConnectAsync(_api, await _api.LoginAsync("sami"));
        await using var lina = await HubProbe.ConnectAsync(_api, await _api.LoginAsync("lina"));
        await using var manager = await HubProbe.ConnectAsync(_api, await _api.LoginAsync("manager"));

        var (token, _) = await _api.ScanAsync(2);
        var orderId = await _api.OrderAsync(token, ("Latte", 1));
        using var barista = await _api.StaffAsync("bassam");
        await _api.PostAsync(barista, $"/api/kitchen/orders/{orderId}/start");
        await _api.PostAsync(barista, $"/api/kitchen/orders/{orderId}/ready");

        var alert = await sami.WaitAsync("orderReady", e => e.GetProperty("orderId").GetGuid() == orderId);
        Assert.Equal(2, alert.GetProperty("tableNumber").GetInt32());
        await manager.WaitAsync("orderReady", e => e.GetProperty("orderId").GetGuid() == orderId);

        await Task.Delay(600);
        Assert.False(lina.Has("orderReady"), "A staff member of another zone must not be alerted.");
    }

    [Fact]
    public async Task Serving_is_tracked_with_who_served_it()
    {
        await using var manager = await HubProbe.ConnectAsync(_api, await _api.LoginAsync("manager"));
        var (token, _) = await _api.ScanAsync(3);
        var orderId = await _api.OrderAsync(token, ("Espresso", 1));

        await _api.ServeAsync(orderId);

        var served = await manager.WaitAsync("orderServed", e => e.GetProperty("orderId").GetGuid() == orderId);
        Assert.Equal(await _api.UserId("Sami"), served.GetProperty("servedByUserId").GetGuid());
    }

    [Fact]
    public async Task A_guest_only_receives_the_events_of_their_own_session()
    {
        var (tokenA, _) = await _api.ScanAsync(4);
        var (tokenB, _) = await _api.ScanAsync(5);
        await using var guestA = await HubProbe.ConnectAsync(_api, sessionToken: tokenA);
        await using var guestB = await HubProbe.ConnectAsync(_api, sessionToken: tokenB);
        Assert.True(guestA.IsConnected);
        Assert.True(guestB.IsConnected);

        var orderId = await _api.OrderAsync(tokenA, ("Latte", 1));
        using var barista = await _api.StaffAsync("bassam");
        await _api.PostAsync(barista, $"/api/kitchen/orders/{orderId}/start");

        await guestA.WaitAsync("orderUpdated", e => e.GetProperty("orderId").GetGuid() == orderId && e.GetProperty("status").GetString() == "Pending");
        await guestA.WaitAsync("orderUpdated", e => e.GetProperty("orderId").GetGuid() == orderId && e.GetProperty("status").GetString() == "Preparing");
        await Task.Delay(600);
        Assert.False(guestB.Has("orderUpdated"), "Another table's guest must never see this order.");
    }

    [Fact]
    public async Task Paying_by_visa_tells_the_floor_which_table_paid_without_anyone_walking_over()
    {
        await using var sami = await HubProbe.ConnectAsync(_api, await _api.LoginAsync("sami"));
        var (token, _) = await _api.ScanAsync(6);
        await using var guest = await HubProbe.ConnectAsync(_api, sessionToken: token);
        var order = await _api.OrderAsync(token, ("Latte", 2));
        await _api.ServeAsync(order);
        using var guestHttp = _api.Client(sessionToken: token);
        await _api.PostAsync(guestHttp, "/api/public/bill");
        var visa = await _api.PostAsync(guestHttp, "/api/public/payment/visa");

        await _api.PostAsync(_api.Client(), "/api/dev/visa/simulate", new { reference = visa.Body.GetProperty("reference").GetString() });

        var paid = await sami.WaitAsync("tablePaid", e => Table(e, 6));
        Assert.Equal("Visa", paid.GetProperty("method").GetString());
        Assert.Contains("paid via Visa", paid.GetProperty("message").GetString());
        await guest.WaitAsync("invoiceUpdated", e => e.TryGetProperty("status", out var s) && s.GetString() == "Paid");
    }

    [Fact]
    public async Task Cash_and_cliq_requests_and_bill_requests_reach_the_floor()
    {
        await using var sami = await HubProbe.ConnectAsync(_api, await _api.LoginAsync("sami"));
        var (token, _) = await _api.ScanAsync(7);
        using var guest = _api.Client(sessionToken: token);
        await _api.OrderAsync(token, ("Espresso", 1));

        await _api.PostAsync(guest, "/api/public/bill");
        await sami.WaitAsync("billRequested", e => Table(e, 7));

        await _api.PostAsync(guest, "/api/public/payment/method", new { method = "Cash" });
        await sami.WaitAsync("cashPaymentRequested", e => Table(e, 7));

        var (token2, _) = await _api.ScanAsync(8);
        using var guest2 = _api.Client(sessionToken: token2);
        await _api.OrderAsync(token2, ("Espresso", 1));
        await _api.PostAsync(guest2, "/api/public/bill");
        await _api.PostAsync(guest2, "/api/public/payment/method", new { method = "CliQ" });
        await sami.WaitAsync("cliqAwaitingVerification", e => Table(e, 8));
    }

    [Fact]
    public async Task Service_requests_alert_the_assigned_staff_member()
    {
        // table 11 is on the terrace: assigned to Lina; Sami must not be alerted.
        await using var lina = await HubProbe.ConnectAsync(_api, await _api.LoginAsync("lina"));
        await using var sami = await HubProbe.ConnectAsync(_api, await _api.LoginAsync("sami"));
        var (token, _) = await _api.ScanAsync(11);
        using var guest = _api.Client(sessionToken: token);

        var created = await _api.PostAsync(guest, "/api/public/service-requests", new { type = "CallStaff" });
        Assert.Equal(200, created.Http);

        var alert = await lina.WaitAsync("serviceRequested", e => Table(e, 11));
        Assert.Equal("CallStaff", alert.GetProperty("type").GetString());
        await Task.Delay(600);
        Assert.False(sami.Has("serviceRequested"), "Another zone's staff member must not be alerted.");
    }

    [Fact]
    public async Task Resetting_the_table_ends_the_guests_live_session()
    {
        var tableId = await _api.TableId(9);
        var (token, _) = await _api.ScanAsync(9);
        await using var guestProbe = await HubProbe.ConnectAsync(_api, sessionToken: token);
        using var guest = _api.Client(sessionToken: token);
        using var staff = await _api.StaffAsync("lina"); // table 9 is on the terrace
        var order = await _api.OrderAsync(token, ("Espresso", 1));
        await _api.ServeAsync(order);
        await _api.PostAsync(guest, "/api/public/bill");
        await _api.PostAsync(guest, "/api/public/payment/method", new { method = "Cash" });
        await _api.PostAsync(staff, $"/api/floor/tables/{tableId}/confirm-cash");

        await _api.PostAsync(staff, $"/api/floor/tables/{tableId}/complete-reset");

        var ended = await guestProbe.WaitAsync("sessionEnded");
        Assert.Equal("Completed", ended.GetProperty("reason").GetString());
    }

    [Fact]
    public async Task Unknown_listeners_are_not_allowed_on_the_hub()
    {
        await using var nobody = await HubProbe.ConnectAsync(_api);
        Assert.True(await nobody.BecomesDisconnectedAsync());

        await using var bogus = await HubProbe.ConnectAsync(_api, sessionToken: "this-token-does-not-exist-0123456789abcdef");
        Assert.True(await bogus.BecomesDisconnectedAsync());

        await using var garbageJwt = await HubProbe.ConnectAsync(_api, jwt: "not.a.jwt");
        Assert.True(await garbageJwt.BecomesDisconnectedAsync());
    }

    [Fact]
    public async Task A_session_token_stops_working_on_the_hub_after_the_reset()
    {
        var tableId = await _api.TableId(10);
        var (token, _) = await _api.ScanAsync(10);
        using var staff = await _api.StaffAsync("lina");
        await _api.PostAsync(staff, $"/api/floor/tables/{tableId}/abandon");

        await using var old = await HubProbe.ConnectAsync(_api, sessionToken: token);

        Assert.True(await old.BecomesDisconnectedAsync());
    }
}
