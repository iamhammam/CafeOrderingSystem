namespace CafeOrdering.Infrastructure.Persistence;

/// <summary>Login data kept outside the domain User on purpose (the domain knows roles, not passwords).</summary>
public sealed class UserCredential
{
    private UserCredential() { }

    public Guid UserId { get; private set; }
    public string Username { get; private set; } = string.Empty;
    public string PasswordHash { get; private set; } = string.Empty;
    public int FailedAttempts { get; private set; }
    public DateTimeOffset? LockedUntil { get; private set; }
    public DateTimeOffset PasswordChangedAt { get; private set; }

    public static UserCredential Create(Guid userId, string username, string passwordHash, DateTimeOffset now)
    {
        var name = Normalize(username);
        if (name.Length is < 3 or > 50 || !name.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-'))
            throw new ArgumentException("Username must be 3-50 characters: letters, digits, '.', '_' or '-'.", nameof(username));
        if (string.IsNullOrWhiteSpace(passwordHash)) throw new ArgumentException("Password hash is required.", nameof(passwordHash));

        return new UserCredential { UserId = userId, Username = name, PasswordHash = passwordHash, PasswordChangedAt = now };
    }

    public static string Normalize(string username) => (username ?? string.Empty).Trim().ToLowerInvariant();

    public bool IsLocked(DateTimeOffset now) => LockedUntil is { } until && until > now;

    public void RegisterFailure(DateTimeOffset now, int maxAttempts, TimeSpan lockout)
    {
        FailedAttempts++;
        if (FailedAttempts >= maxAttempts)
        {
            LockedUntil = now + lockout;
            FailedAttempts = 0;
        }
    }

    public void RegisterSuccess()
    {
        FailedAttempts = 0;
        LockedUntil = null;
    }

    public void ChangePassword(string newHash, DateTimeOffset now)
    {
        PasswordHash = newHash;
        PasswordChangedAt = now;
        RegisterSuccess();
    }
}
