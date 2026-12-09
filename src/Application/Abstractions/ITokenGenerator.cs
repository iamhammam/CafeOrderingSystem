namespace CafeOrdering.Application.Abstractions;

public interface ITokenGenerator
{
    /// <summary>256-bit cryptographically random, URL-safe (43 chars). One per session; never printed on stickers.</summary>
    string NewSessionToken();

    /// <summary>6-digit join PIN (rotated on every reset).</summary>
    string NewJoinPin();

    /// <summary>Unguessable 12-char lowercase slug used in the table QR URL.</summary>
    string NewTableCode();
}
