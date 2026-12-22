namespace CafeOrdering.Api.Infrastructure;

public sealed class JwtOptions
{
    public string Issuer { get; set; } = string.Empty;
    public string Audience { get; set; } = string.Empty;
    /// <summary>HMAC key (>= 32 chars). Provide via environment variable Jwt__Key / secret store. Never commit.</summary>
    public string Key { get; set; } = string.Empty;
    public int ExpiryMinutes { get; set; } = 480;
}

public sealed class SecurityOptions
{
    public int Pbkdf2Iterations { get; set; } = 600_000;
    public int LoginMaxFailedAttempts { get; set; } = 5;
    public int LoginLockoutMinutes { get; set; } = 15;
}

public sealed class RateLimitOptions
{
    public int LoginPerMinute { get; set; } = 10;
    public int ScanPerMinute { get; set; } = 20;
    public int JoinPerMinute { get; set; } = 5;
    public int PublicPerMinute { get; set; } = 120;
    public int WebhookPerMinute { get; set; } = 300;
}

public sealed class CliQOptions
{
    public string Alias { get; set; } = string.Empty;
    public string Iban { get; set; } = string.Empty;
    public string AccountName { get; set; } = string.Empty;
}

public sealed class PaymentOptions
{
    /// <summary>Webhook HMAC secret (>= 32 chars). Provide via environment variable Payments__WebhookSecret.</summary>
    public string WebhookSecret { get; set; } = string.Empty;
    public string CheckoutBaseUrl { get; set; } = string.Empty;
    /// <summary>Dev/test only: exposes POST /api/dev/visa/simulate. Startup fails if enabled in Production.</summary>
    public bool EnableSimulator { get; set; }
}

public sealed class SeedOptions
{
    public bool Enabled { get; set; }
    public string DemoPassword { get; set; } = string.Empty;
}

public sealed class BootstrapOptions
{
    public string ManagerUsername { get; set; } = string.Empty;
    public string ManagerPassword { get; set; } = string.Empty;
}

public sealed class CorsOptionsSection
{
    public string[] Origins { get; set; } = Array.Empty<string>();
}

public sealed class ForwardedHeadersSection
{
    public string[] KnownProxies { get; set; } = Array.Empty<string>();
}
