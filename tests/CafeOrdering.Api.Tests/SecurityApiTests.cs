using System.Net.Http.Json;
using System.Text;

namespace CafeOrdering.Api.Tests;

public class SecurityApiTests : IClassFixture<ApiFixture>
{
    private readonly TestApi _api;

    public SecurityApiTests(ApiFixture fixture) => _api = fixture.Api;

    [Fact]
    public async Task Every_response_carries_the_security_headers()
    {
        using var client = _api.Client();
        var response = await client.GetAsync("/health");

        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("DENY", response.Headers.GetValues("X-Frame-Options").Single());
        Assert.Equal("no-referrer", response.Headers.GetValues("Referrer-Policy").Single());
        Assert.Contains("default-src 'none'", response.Headers.GetValues("Content-Security-Policy").Single());
        Assert.Contains("no-store", response.Headers.GetValues("Cache-Control").Single());

        var error = await client.GetAsync("/api/public/session"); // 401 problem response
        Assert.Equal("nosniff", error.Headers.GetValues("X-Content-Type-Options").Single());
    }

    [Fact]
    public async Task Correlation_ids_are_echoed_when_valid_and_replaced_when_not()
    {
        using var client = _api.Client();

        using var good = new HttpRequestMessage(HttpMethod.Get, "/health");
        good.Headers.Add("X-Correlation-Id", "test-correlation-12345");
        var echoed = await client.SendAsync(good);
        Assert.Equal("test-correlation-12345", echoed.Headers.GetValues("X-Correlation-Id").Single());

        foreach (var bad in new[] { "abc", "has spaces in it!!", new string('x', 100) })
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, "/health");
            request.Headers.TryAddWithoutValidation("X-Correlation-Id", bad);
            var response = await client.SendAsync(request);
            var id = response.Headers.GetValues("X-Correlation-Id").Single();
            Assert.NotEqual(bad, id);
            Assert.Equal(32, id.Length);
        }
    }

    [Fact]
    public async Task Problem_responses_follow_one_shape_and_carry_the_correlation_id()
    {
        using var client = _api.Client();
        var result = await _api.GetAsync(client, "/api/public/session");

        Assert.Equal(401, result.Http);
        Assert.Equal("application/problem+json", result.Response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("unauthorized", result.Code);
        Assert.Equal(401, result.Body.GetProperty("status").GetInt32());
        Assert.Equal(result.Response.Headers.GetValues("X-Correlation-Id").Single(), result.Body.GetProperty("correlationId").GetString());
    }

    [Fact]
    public async Task Malformed_json_and_unknown_enum_values_are_400_not_500()
    {
        using var client = _api.Client();

        var broken = await _api.PostRawAsync(client, "/api/auth/login", "{ this is not json", null);
        Assert.Equal(400, broken.Http);

        var (token, _) = await _api.ScanAsync(12);
        using var guest = _api.Client(sessionToken: token);
        var badEnum = await _api.PostAsync(guest, "/api/public/payment/method", new { method = "Bitcoin" });
        Assert.Equal(400, badEnum.Http);
        Assert.Equal("bad_request", badEnum.Code);
    }

    [Fact]
    public async Task Cors_allows_only_the_configured_front_end_origins()
    {
        using var client = _api.Client();

        using var allowed = new HttpRequestMessage(HttpMethod.Options, "/api/public/menu");
        allowed.Headers.Add("Origin", "http://localhost:5173");
        allowed.Headers.Add("Access-Control-Request-Method", "GET");
        var ok = await client.SendAsync(allowed);
        Assert.Equal("http://localhost:5173", ok.Headers.GetValues("Access-Control-Allow-Origin").Single());

        using var denied = new HttpRequestMessage(HttpMethod.Options, "/api/public/menu");
        denied.Headers.Add("Origin", "https://evil.example");
        denied.Headers.Add("Access-Control-Request-Method", "GET");
        var no = await client.SendAsync(denied);
        Assert.False(no.Headers.Contains("Access-Control-Allow-Origin"));
    }

    [Fact]
    public async Task The_dev_simulator_only_works_for_real_payment_references()
    {
        using var client = _api.Client();
        var result = await _api.PostAsync(client, "/api/dev/visa/simulate", new { reference = "pi_nope" });
        Assert.Equal(404, result.Http);
    }
}

public class RateLimitApiTests : IClassFixture<StrictLimitsFixture>
{
    private readonly TestApi _api;

    public RateLimitApiTests(StrictLimitsFixture fixture) => _api = fixture.Api;

    [Fact]
    public async Task Login_is_limited_per_client()
    {
        using var client = _api.Client();
        for (var i = 0; i < 3; i++)
            Assert.Equal(401, (await _api.PostAsync(client, "/api/auth/login", new { username = "ghost", password = "bad-password" })).Http);

        var limited = await _api.PostAsync(client, "/api/auth/login", new { username = "ghost", password = "bad-password" });

        Assert.Equal(429, limited.Http);
        Assert.Equal("rate_limited", limited.Code);
        Assert.True(limited.Response.Headers.Contains("Retry-After"));
    }

    [Fact]
    public async Task Scanning_is_limited_per_client()
    {
        using var client = _api.Client();
        Assert.Equal(200, (await _api.PostAsync(client, $"/api/public/tables/{await _api.TableCode(1)}/scan")).Http);
        Assert.Equal(200, (await _api.PostAsync(client, $"/api/public/tables/{await _api.TableCode(2)}/scan")).Http);

        var limited = await _api.PostAsync(client, $"/api/public/tables/{await _api.TableCode(3)}/scan");
        Assert.Equal(429, limited.Http);
    }

    [Fact]
    public async Task Pin_guessing_is_throttled_per_client_and_table()
    {
        var code = await _api.TableCode(5);
        var other = await _api.TableCode(6);
        using var client = _api.Client();

        for (var i = 0; i < 2; i++)
            Assert.Equal(403, (await _api.PostAsync(client, $"/api/public/tables/{code}/join", new { pin = "000000" })).Http);

        Assert.Equal(429, (await _api.PostAsync(client, $"/api/public/tables/{code}/join", new { pin = "000001" })).Http);
        Assert.Equal(403, (await _api.PostAsync(client, $"/api/public/tables/{other}/join", new { pin = "000000" })).Http); // separate bucket
    }
}
