using System.Globalization;
using System.Security.Cryptography;
using CafeOrdering.Application.Abstractions;

namespace CafeOrdering.Application.Security;

/// <summary>All randomness comes from <see cref="RandomNumberGenerator"/> (CSPRNG). Never use System.Random for tokens.</summary>
public sealed class SecureTokenGenerator : ITokenGenerator
{
    // No look-alike characters (0/o, 1/l/i) so staff can read codes aloud.
    private const string CodeAlphabet = "abcdefghjkmnpqrstuvwxyz23456789";
    private const int TableCodeLength = 12;

    public string NewSessionToken()
    {
        var bytes = RandomNumberGenerator.GetBytes(32);
        return Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    public string NewJoinPin() =>
        RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6", CultureInfo.InvariantCulture);

    public string NewTableCode()
    {
        var chars = new char[TableCodeLength];
        for (var i = 0; i < chars.Length; i++)
            chars[i] = CodeAlphabet[RandomNumberGenerator.GetInt32(CodeAlphabet.Length)]; // unbiased
        return new string(chars);
    }
}
