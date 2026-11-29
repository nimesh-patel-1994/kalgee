namespace Kalgee.Application.Auth;

/// <summary>Configuration section <c>Auth</c> (TS-002). The signing key comes from user-secrets or the secret store, never from source control.</summary>
public sealed class AuthOptions
{
    public const string SectionName = "Auth";

    /// <summary>Smallest signing key: 256 bits (SEC-BE-003).</summary>
    public const int MinSigningKeyBytes = 32;

    public static readonly TimeSpan AccessTokenLifetime = TimeSpan.FromMinutes(10);
    public static readonly TimeSpan RefreshTokenLifetime = TimeSpan.FromDays(30);

    /// <summary>A rotated refresh token presented again within this window is a tab race (409), not theft.</summary>
    /// <summary>A 'login as' session and its token, without refresh (TS-006).</summary>
    public static readonly TimeSpan ImpersonationLifetime = TimeSpan.FromMinutes(30);

    public static readonly TimeSpan RefreshRaceWindow = TimeSpan.FromSeconds(10);

    /// <summary><c>last_activity_at</c> is written at most this often.</summary>
    public static readonly TimeSpan ActivityWriteInterval = TimeSpan.FromSeconds(60);

    public string Issuer { get; set; } = "kalgee";

    public string Audience { get; set; } = "kalgee-api";

    /// <summary>HS256 key as text, at least 32 bytes in UTF-8.</summary>
    public string SigningKey { get; set; } = string.Empty;

    /// <summary><c>kid</c> header of issued tokens, for key rotation.</summary>
    public string SigningKeyId { get; set; } = "k1";

    /// <summary>Server-side inactivity limit (REQ-003, OQ-T1); the company override arrives with WB-1.3.1.</summary>
    public int IdleTimeoutMinutes { get; set; } = 30;

    /// <summary>Base URL of the admin app for reset and invite links; never taken from the request (SEC-BE-005).</summary>
    public Uri? AdminBaseUrl { get; set; }
}
