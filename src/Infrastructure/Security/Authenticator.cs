using CafeOrdering.Application.Abstractions;
using CafeOrdering.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CafeOrdering.Infrastructure.Security;

public sealed class AuthenticatorOptions
{
    public int MaxFailedAttempts { get; init; } = 5;
    public TimeSpan Lockout { get; init; } = TimeSpan.FromMinutes(15);
}

/// <summary>
/// Verifies credentials. Unknown users cost the same CPU as known ones (no timing oracle) and the caller can not tell
/// "unknown user" from "wrong password". Repeated failures lock the account temporarily.
/// </summary>
public sealed class Authenticator : IAuthenticator
{
    private readonly CafeDbContext _db;
    private readonly IPasswordHasher _hasher;
    private readonly TimeProvider _clock;
    private readonly AuthenticatorOptions _options;
    private readonly string _dummyHash;

    public Authenticator(CafeDbContext db, IPasswordHasher hasher, TimeProvider clock, AuthenticatorOptions options)
    {
        _db = db;
        _hasher = hasher;
        _clock = clock;
        _options = options;
        _dummyHash = hasher.Hash("dummy-password-for-timing-equalisation");
    }

    public async Task<LoginResult> LoginAsync(string username, string password, CancellationToken ct = default)
    {
        var name = UserCredential.Normalize(username);
        var now = _clock.GetUtcNow();
        var credential = await _db.UserCredentials.FirstOrDefaultAsync(c => c.Username == name, ct);

        if (credential is null)
        {
            _hasher.Verify(password ?? string.Empty, _dummyHash);
            return LoginResult.Failed();
        }

        if (credential.IsLocked(now)) return LoginResult.Locked();

        var user = await _db.Users.FirstAsync(u => u.Id == credential.UserId, ct);
        var passwordOk = _hasher.Verify(password ?? string.Empty, credential.PasswordHash);

        if (!passwordOk || !user.IsActive)
        {
            credential.RegisterFailure(now, _options.MaxFailedAttempts, _options.Lockout);
            await _db.SaveChangesAsync(ct);
            return credential.IsLocked(now) ? LoginResult.Locked() : LoginResult.Failed();
        }

        if (credential.FailedAttempts != 0 || credential.LockedUntil is not null)
        {
            credential.RegisterSuccess();
            await _db.SaveChangesAsync(ct);
        }
        return LoginResult.Success(new AuthenticatedUser(user.Id, user.Name, user.Role));
    }
}
