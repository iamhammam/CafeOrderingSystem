using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using CafeOrdering.Application.Abstractions;
using Microsoft.IdentityModel.Tokens;

namespace CafeOrdering.Api.Infrastructure;

public sealed class JwtTokenService
{
    private readonly JwtOptions _options;
    private readonly TimeProvider _clock;
    private readonly SigningCredentials _credentials;

    public JwtTokenService(JwtOptions options, TimeProvider clock)
    {
        _options = options;
        _clock = clock;
        _credentials = new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(options.Key)), SecurityAlgorithms.HmacSha256);
    }

    public (string Token, DateTimeOffset ExpiresAt) Create(AuthenticatedUser user)
    {
        var now = _clock.GetUtcNow();
        var expires = now.AddMinutes(_options.ExpiryMinutes);
        var claims = new[]
        {
            new Claim("sub", user.Id.ToString()),
            new Claim("name", user.Name),
            new Claim("role", user.Role.ToString()),
            new Claim("jti", Guid.NewGuid().ToString("N"))
        };
        var jwt = new JwtSecurityToken(_options.Issuer, _options.Audience, claims, now.UtcDateTime, expires.UtcDateTime, _credentials);
        return (new JwtSecurityTokenHandler().WriteToken(jwt), expires);
    }
}
