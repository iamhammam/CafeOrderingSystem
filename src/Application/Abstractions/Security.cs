using CafeOrdering.Domain.Enums;

namespace CafeOrdering.Application.Abstractions;

public interface IPasswordHasher
{
    string Hash(string password);
    bool Verify(string password, string hash);
}

public sealed record AuthenticatedUser(Guid Id, string Name, UserRole Role);

public sealed record LoginResult(AuthenticatedUser? User, bool LockedOut)
{
    public static LoginResult Success(AuthenticatedUser user) => new(user, false);
    public static LoginResult Failed() => new(null, false);
    public static LoginResult Locked() => new(null, true);
}

public interface IAuthenticator
{
    Task<LoginResult> LoginAsync(string username, string password, CancellationToken ct = default);
}

public static class PasswordPolicy
{
    public const int MinLength = 10;
    public const int MaxLength = 200;

    public static bool IsAcceptable(string? password) =>
        password is not null && password.Length >= MinLength && password.Length <= MaxLength && !string.IsNullOrWhiteSpace(password);
}
