using System.Net.Http.Headers;
using CafeOrdering.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace CafeOrdering.Api.Tests;

public class AuthApiTests : IClassFixture<ApiFixture>
{
    private readonly TestApi _api;

    public AuthApiTests(ApiFixture fixture) => _api = fixture.Api;

    [Fact]
    public async Task Login_returns_a_jwt_and_the_role_and_me_works()
    {
        using var anon = _api.Client();
        var login = await _api.PostAsync(anon, "/api/auth/login", new { username = "sami", password = TestApi.DemoPassword });

        Assert.Equal(200, login.Http);
        Assert.Equal("Staff", login.Body.GetProperty("user").GetProperty("role").GetString());
        Assert.False(string.IsNullOrEmpty(login.Body.GetProperty("token").GetString()));
        Assert.Equal(3, login.Body.GetProperty("token").GetString()!.Split('.').Length);

        using var staff = _api.Client(login.Body.GetProperty("token").GetString());
        var me = await _api.GetAsync(staff, "/api/auth/me");
        Assert.Equal(200, me.Http);
        Assert.Equal("Staff", me.Body.GetProperty("role").GetString());
        Assert.Equal("Sami Nasser", me.Body.GetProperty("name").GetString());
    }

    [Fact]
    public async Task Wrong_password_and_unknown_user_get_the_same_answer()
    {
        using var anon = _api.Client();
        var wrong = await _api.PostAsync(anon, "/api/auth/login", new { username = "sami", password = "definitely-wrong" });
        var unknown = await _api.PostAsync(anon, "/api/auth/login", new { username = "ghost", password = "definitely-wrong" });

        Assert.Equal(401, wrong.Http);
        Assert.Equal(401, unknown.Http);
        Assert.Equal("invalid_credentials", wrong.Code);
        Assert.Equal(wrong.Body.GetProperty("title").GetString(), unknown.Body.GetProperty("title").GetString());
    }

    [Fact]
    public async Task Missing_fields_are_a_validation_error()
    {
        using var anon = _api.Client();
        Assert.Equal(400, (await _api.PostAsync(anon, "/api/auth/login", new { username = "", password = "x" })).Http);
        Assert.Equal(400, (await _api.PostAsync(anon, "/api/auth/login", new { username = "sami" })).Http);
        Assert.Equal(400, (await _api.PostAsync(anon, "/api/auth/login", new { username = new string('a', 51), password = "x" })).Http);
    }

    [Fact]
    public async Task Repeated_failures_lock_the_account_even_for_the_right_password()
    {
        using var anon = _api.Client();
        for (var i = 0; i < 4; i++)
            Assert.Equal(401, (await _api.PostAsync(anon, "/api/auth/login", new { username = "rania", password = "bad-password" })).Http);

        var fifth = await _api.PostAsync(anon, "/api/auth/login", new { username = "rania", password = "bad-password" });
        Assert.Equal(429, fifth.Http);
        Assert.Equal("account_locked", fifth.Code);

        var correct = await _api.PostAsync(anon, "/api/auth/login", new { username = "rania", password = TestApi.DemoPassword });
        Assert.Equal(429, correct.Http);
    }

    [Fact]
    public async Task Protected_endpoints_need_a_valid_token()
    {
        using var anon = _api.Client();
        Assert.Equal(401, (await _api.GetAsync(anon, "/api/auth/me")).Http);
        Assert.Equal(401, (await _api.GetAsync(anon, "/api/floor/tables")).Http);
        Assert.Equal(401, (await _api.GetAsync(anon, "/api/kitchen/orders")).Http);

        using var garbage = _api.Client("not.a.jwt");
        Assert.Equal(401, (await _api.GetAsync(garbage, "/api/floor/tables")).Http);

        var good = await _api.LoginAsync("manager");
        var parts = good.Split('.');
        using var tampered = _api.Client($"{parts[0]}.{parts[1]}.{new string('A', parts[2].Length)}");
        Assert.Equal(401, (await _api.GetAsync(tampered, "/api/floor/tables")).Http);
    }

    [Fact]
    public async Task A_deactivated_user_loses_access_immediately()
    {
        var token = await _api.LoginAsync("lina");
        using var client = _api.Client(token);
        Assert.Equal(200, (await _api.GetAsync(client, "/api/floor/tables")).Http);

        await _api.WithDb(async db =>
        {
            var manager = await db.Users.FirstAsync(u => u.Role == UserRole.Manager);
            var lina = await db.Users.FirstAsync(u => u.Name.StartsWith("Lina"));
            lina.SetActive(manager, false, DateTimeOffset.UtcNow);
            await db.SaveChangesAsync();
            return 0;
        });

        Assert.Equal(401, (await _api.GetAsync(client, "/api/floor/tables")).Http); // the old token is dead
        using var anon = _api.Client();
        Assert.Equal(401, (await _api.PostAsync(anon, "/api/auth/login", new { username = "lina", password = TestApi.DemoPassword })).Http);
    }

    [Fact]
    public async Task Roles_decide_which_screens_a_user_may_call()
    {
        using var barista = await _api.StaffAsync("bassam");
        using var staff = await _api.StaffAsync("sami");
        using var manager = await _api.StaffAsync("manager");

        Assert.Equal(200, (await _api.GetAsync(barista, "/api/kitchen/orders")).Http);
        Assert.Equal(403, (await _api.GetAsync(barista, "/api/floor/tables")).Http);
        Assert.Equal(403, (await _api.GetAsync(barista, "/api/floor/service-requests")).Http);

        Assert.Equal(200, (await _api.GetAsync(staff, "/api/kitchen/orders")).Http);
        Assert.Equal(200, (await _api.GetAsync(staff, "/api/floor/tables")).Http);

        Assert.Equal(200, (await _api.GetAsync(manager, "/api/kitchen/orders")).Http);
        Assert.Equal(200, (await _api.GetAsync(manager, "/api/floor/tables")).Http);

        var someOrder = Guid.NewGuid();
        Assert.Equal(403, (await _api.PostAsync(staff, $"/api/kitchen/orders/{someOrder}/start")).Http);   // only barista/manager prepare
        Assert.Equal(403, (await _api.PostAsync(barista, $"/api/floor/orders/{someOrder}/serve")).Http);   // only staff/manager serve
    }
}
