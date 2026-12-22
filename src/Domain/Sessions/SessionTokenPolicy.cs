using CafeOrdering.Domain.Common;

namespace CafeOrdering.Domain.Sessions;

/// <summary>Defence in depth: the domain refuses weak / malformed tokens even if a caller passes one.</summary>
public static class SessionTokenPolicy
{
    public const int MinLength = 32;
    public const int MaxLength = 128;

    public static bool IsStrong(string? token)
    {
        if (string.IsNullOrEmpty(token) || token.Length < MinLength || token.Length > MaxLength) return false;
        foreach (var c in token)
        {
            if (!(char.IsAsciiLetterOrDigit(c) || c == '-' || c == '_')) return false;
        }
        // Reject trivial low-entropy values like "aaaaaaaa..." .
        return token.Distinct().Count() >= 10;
    }

    public static void EnsureStrong(string? token)
    {
        if (!IsStrong(token))
            throw Guard.Invalid("Session token is not strong enough (use a 256-bit random URL-safe token).");
    }
}
