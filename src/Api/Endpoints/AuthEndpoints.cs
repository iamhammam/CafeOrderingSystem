using CafeOrdering.Api.Infrastructure;
using CafeOrdering.Application.Abstractions;
using CafeOrdering.Domain.Enums;

namespace CafeOrdering.Api.Endpoints;

public sealed record LoginRequest(string? Username, string? Password);
public sealed record UserInfo(Guid Id, string Name, UserRole Role);
public sealed record LoginResponse(string Token, DateTimeOffset ExpiresAt, UserInfo User);

public static class AuthEndpoints
{
    public static void Map(IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/auth").WithTags("Auth");

        group.MapPost("/login", async (HttpContext http, LoginRequest body, IAuthenticator auth, JwtTokenService jwt, CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(body.Username) || string.IsNullOrEmpty(body.Password)
                || body.Username.Length > 50 || body.Password.Length > PasswordPolicy.MaxLength)
                return Problems.Result(http, 400, "validation_failed", "Username and password are required.");

            var result = await auth.LoginAsync(body.Username, body.Password, ct);
            if (result.LockedOut)
                return Problems.Result(http, 429, "account_locked", "Too many failed attempts. Try again later.");
            if (result.User is null)
                return Problems.Result(http, 401, "invalid_credentials", "Invalid username or password.");

            var (token, expires) = jwt.Create(result.User);
            return Results.Ok(new LoginResponse(token, expires, new UserInfo(result.User.Id, result.User.Name, result.User.Role)));
        }).RequireRateLimiting("login").AllowAnonymous();

        group.MapGet("/me", (System.Security.Claims.ClaimsPrincipal user) =>
            Results.Ok(new
            {
                id = user.FindFirst("sub")?.Value,
                name = user.FindFirst("name")?.Value,
                role = user.FindFirst("role")?.Value
            })).RequireAuthorization();
    }
}
