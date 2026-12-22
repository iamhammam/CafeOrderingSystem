namespace CafeOrdering.Api.Tests;

public class ManagerApiTests : IClassFixture<ApiFixture>
{
    private readonly TestApi _api;

    public ManagerApiTests(ApiFixture fixture) => _api = fixture.Api;

    [Fact]
    public async Task The_manager_gets_one_permanent_qr_link_per_table()
    {
        using var manager = await _api.StaffAsync("manager");
        var result = await _api.GetAsync(manager, "/api/manager/tables/qr");

        Assert.Equal(200, result.Http);
        Assert.Equal(12, result.Body.GetArrayLength());
        foreach (var row in result.Body.EnumerateArray())
        {
            var code = row.GetProperty("tableCode").GetString()!;
            var qrUrl = row.GetProperty("qrUrl").GetString()!;
            Assert.Equal($"https://cafe.example.test/t/{code}", qrUrl);
            Assert.Matches("^[a-z0-9]{12}$", code);
        }
        Assert.Equal(12, result.Body.EnumerateArray().Select(r => r.GetProperty("tableCode").GetString()).Distinct().Count());
    }

    [Fact]
    public async Task The_qr_link_never_contains_a_session_token_and_stays_the_same_across_sessions()
    {
        using var manager = await _api.StaffAsync("manager");
        var before = await _api.GetAsync(manager, "/api/manager/tables/qr");

        var (token, _) = await _api.ScanAsync(1);

        var after = await _api.GetAsync(manager, "/api/manager/tables/qr");
        Assert.Equal(before.Body.ToString(), after.Body.ToString());
        Assert.DoesNotContain(token, after.Body.ToString());
    }

    [Fact]
    public async Task Only_the_manager_can_read_the_qr_list()
    {
        using var anonymous = _api.Client();
        using var staff = await _api.StaffAsync("sami");
        using var barista = await _api.StaffAsync("bassam");

        Assert.Equal(401, (await _api.GetAsync(anonymous, "/api/manager/tables/qr")).Http);
        Assert.Equal(403, (await _api.GetAsync(staff, "/api/manager/tables/qr")).Http);
        Assert.Equal(403, (await _api.GetAsync(barista, "/api/manager/tables/qr")).Http);
    }
}
