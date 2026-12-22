using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using CafeOrdering.Infrastructure.Payments;
using CafeOrdering.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CafeOrdering.Api.Tests;

public sealed record ApiResult(HttpStatusCode Status, JsonElement Body, HttpResponseMessage Response)
{
    public int Http => (int)Status;

    /// <summary>The machine-readable "code" of a problem response.</summary>
    public string Code => Body.ValueKind == JsonValueKind.Object && Body.TryGetProperty("code", out var c) ? c.GetString() ?? "" : "";

    public static async Task<ApiResult> FromAsync(HttpResponseMessage response)
    {
        var text = await response.Content.ReadAsStringAsync();
        JsonElement body = default;
        var mediaType = response.Content.Headers.ContentType?.MediaType ?? "";
        if (text.Length > 0 && mediaType.Contains("json"))
            body = JsonDocument.Parse(text).RootElement.Clone();
        return new ApiResult(response.StatusCode, body, response);
    }
}

/// <summary>
/// A full API instance (real middleware, JWT, rate limiting, SignalR) on an in-memory SQLite database.
/// Configuration goes through environment variables because Program.cs reads settings before the host is built.
/// </summary>
public sealed class TestApi : IDisposable
{
    public const string DemoPassword = "Demo#2026-Cafe";
    public const string WebhookSecret = "test-webhook-secret-0123456789-abcdefghijklmn";
    public const string JwtKey = "test-jwt-signing-key-0123456789-abcdefghijklmnop";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly WebApplicationFactory<Program> _factory;
    private readonly SqliteConnection _keepAlive;
    private readonly Dictionary<string, string?> _previous = new();

    public TestApi(Dictionary<string, string>? overrides = null)
    {
        var database = $"file:cafe-{Guid.NewGuid():N}?mode=memory&cache=shared";
        _keepAlive = new SqliteConnection($"Data Source={database}");
        _keepAlive.Open();

        var settings = new Dictionary<string, string>
        {
            ["ASPNETCORE_ENVIRONMENT"] = "Testing",
            ["ConnectionStrings__Default"] = $"Data Source={database}",
            ["Jwt__Key"] = JwtKey,
            ["Payments__WebhookSecret"] = WebhookSecret,
            ["Payments__EnableSimulator"] = "true",
            ["Seed__Enabled"] = "true",
            ["Seed__DemoPassword"] = DemoPassword,
            ["Security__Pbkdf2Iterations"] = "1000",
            ["Cors__Origins__0"] = "http://localhost:5173",
            ["App__PublicBaseUrl"] = "https://cafe.example.test",
            ["CliQ__Alias"] = "TESTALIAS",
            ["CliQ__Iban"] = "JO00TEST0000000000000000000000",
            ["CliQ__AccountName"] = "Test Cafe",
            ["RateLimiting__LoginPerMinute"] = "100000",
            ["RateLimiting__ScanPerMinute"] = "100000",
            ["RateLimiting__JoinPerMinute"] = "100000",
            ["RateLimiting__PublicPerMinute"] = "100000",
            ["RateLimiting__WebhookPerMinute"] = "100000"
        };
        if (overrides is not null)
            foreach (var (key, value) in overrides) settings[key] = value;

        foreach (var (key, value) in settings)
        {
            _previous[key] = Environment.GetEnvironmentVariable(key);
            Environment.SetEnvironmentVariable(key, value);
        }

        _factory = new WebApplicationFactory<Program>();
        _ = _factory.Server; // boot now so the settings above are consumed
    }

    public TestServer Server => _factory.Server;

    public HttpClient Client(string? bearer = null, string? sessionToken = null)
    {
        var client = _factory.CreateClient();
        if (bearer is not null) client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
        if (sessionToken is not null) client.DefaultRequestHeaders.Add("X-Session-Token", sessionToken);
        return client;
    }

    public async Task<string> LoginAsync(string username, string? password = null)
    {
        using var client = Client();
        var response = await client.PostAsJsonAsync("/api/auth/login", new { username, password = password ?? DemoPassword });
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        return body.GetProperty("token").GetString()!;
    }

    public async Task<HttpClient> StaffAsync(string username) => Client(await LoginAsync(username));

    public async Task<HttpClient> StaffWithPasswordAsync(string username, string password) => Client(await LoginAsync(username, password));

    public async Task<ApiResult> PostAsync(HttpClient client, string url, object? body = null) =>
        await ApiResult.FromAsync(await client.PostAsJsonAsync(url, body ?? new { }, JsonOptions));

    public async Task<ApiResult> GetAsync(HttpClient client, string url) =>
        await ApiResult.FromAsync(await client.GetAsync(url));

    public async Task<ApiResult> PostRawAsync(HttpClient client, string url, string payload, string? signature)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new StringContent(payload, Encoding.UTF8, "application/json")
        };
        if (signature is not null) request.Headers.Add("X-Signature", signature);
        return await ApiResult.FromAsync(await client.SendAsync(request));
    }

    // ---------------------------------------------------------------- database helpers
    public async Task<T> WithDb<T>(Func<CafeDbContext, Task<T>> action)
    {
        using var scope = _factory.Services.CreateScope();
        return await action(scope.ServiceProvider.GetRequiredService<CafeDbContext>());
    }

    public Task<string> TableCode(int number) =>
        WithDb(db => db.Tables.Where(t => t.TableNumber == number).Select(t => t.TableCode).SingleAsync());

    public Task<Guid> TableId(int number) =>
        WithDb(db => db.Tables.Where(t => t.TableNumber == number).Select(t => t.Id).SingleAsync());

    public Task<Guid> MenuId(string name) =>
        WithDb(db => db.MenuItems.Where(m => m.Name == name).Select(m => m.Id).SingleAsync());

    public Task<Guid> UserId(string name) =>
        WithDb(db => db.Users.Where(u => u.Name.StartsWith(name)).Select(u => u.Id).FirstAsync());

    // ---------------------------------------------------------------- scenario helpers
    public async Task<(string Token, string Pin)> ScanAsync(int tableNumber, string? pin = null)
    {
        using var guest = Client();
        var scan = await PostAsync(guest, $"/api/public/tables/{await TableCode(tableNumber)}/scan", pin != null ? new { pin } : new { });
        Assert.Equal(200, scan.Http);
        return (scan.Body.GetProperty("sessionToken").GetString()!, scan.Body.GetProperty("joinPin").GetString()!);
    }

    public async Task<Guid> OrderAsync(string sessionToken, params (string Name, int Quantity)[] lines)
    {
        using var guest = Client(sessionToken: sessionToken);
        var payload = new List<object>();
        foreach (var (name, quantity) in lines)
            payload.Add(new { menuItemId = await MenuId(name), quantity });
        var result = await PostAsync(guest, "/api/public/orders", new { lines = payload });
        Assert.Equal(200, result.Http);
        return result.Body.GetProperty("orderId").GetGuid();
    }

    /// <summary>Barista (bassam) prepares and staff (sami) serves the order through the real endpoints.</summary>
    public async Task ServeAsync(Guid orderId)
    {
        using var barista = await StaffAsync("bassam");
        using var staff = await StaffAsync("sami");
        Assert.Equal(204, (await PostAsync(barista, $"/api/kitchen/orders/{orderId}/start")).Http);
        Assert.Equal(204, (await PostAsync(barista, $"/api/kitchen/orders/{orderId}/ready")).Http);
        Assert.Equal(204, (await PostAsync(staff, $"/api/floor/orders/{orderId}/serve")).Http);
    }

    public static FakeVisaGateway ExternalGateway() =>
        new(new FakeVisaGatewayOptions { WebhookSecret = WebhookSecret }, TimeProvider.System);

    public void Dispose()
    {
        _factory.Dispose();
        _keepAlive.Dispose();
        foreach (var (key, value) in _previous) Environment.SetEnvironmentVariable(key, value);
    }
}

public class ApiFixture : IDisposable
{
    public TestApi Api { get; } = new();

    public void Dispose() => Api.Dispose();
}

/// <summary>Tight rate limits so the 429 behaviour can be tested quickly.</summary>
public class StrictLimitsFixture : IDisposable
{
    public TestApi Api { get; } = new(new Dictionary<string, string>
    {
        ["RateLimiting__LoginPerMinute"] = "3",
        ["RateLimiting__ScanPerMinute"] = "2",
        ["RateLimiting__JoinPerMinute"] = "2"
    });

    public void Dispose() => Api.Dispose();
}
