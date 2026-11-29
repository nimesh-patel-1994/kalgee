using System.Net;

using Kalgee.Domain.Common;

namespace Kalgee.Domain.Users;

public enum DevicePlatform
{
    Web,
    Android,
    Ios,
}

public enum PushProvider
{
    Fcm,
    Apns,
}

/// <summary>One signed-in device of a user (TS-002): refresh-token hashes, activity time, push token.</summary>
[NotAudited]
public sealed class UserSession : AuditedEntity
{
    public const string ReasonLogout = "logout";
    public const string ReasonLogoutAll = "logout-all";
    public const string ReasonRevokedByUser = "revoked-by-user";
    public const string ReasonIdleTimeout = "idle-timeout";
    public const string ReasonExpired = "expired";
    public const string ReasonRefreshReuse = "refresh-reuse";
    public const string ReasonPasswordReset = "password-reset";
    public const string ReasonPasswordChanged = "password-changed";
    public const string ReasonUserInactive = "user-inactive";
    public const string ReasonCompanySuspended = "company-suspended";
    public const string ReasonCompanyDeleted = "company-deleted";
    public const string ReasonCredentialsReset = "credentials-reset";
    public const string ReasonImpersonationEnded = "impersonation-ended";

    public UserSession(Guid userId, Guid? companyId, string deviceName, DevicePlatform platform, DateTimeOffset lastActivityAt)
    {
        UserId = userId;
        CompanyId = companyId;
        DeviceName = deviceName;
        Platform = platform;
        LastActivityAt = lastActivityAt;
    }

    public Guid UserId { get; private set; }

    public Guid? CompanyId { get; private set; }

    /// <summary>Set only on a Super Admin 'login as' session (TS-006, WB-1.1.4).</summary>
    public Guid? ImpersonatedCompanyId { get; private set; }

    public string DeviceName { get; private set; }

    public DevicePlatform Platform { get; private set; }

    public string? AppVersion { get; init; }

    public string? UserAgent { get; init; }

    public IPAddress? IpAddress { get; init; }

#pragma warning disable CA1819 // hash bytes are stored as bytea
    public byte[]? RefreshTokenHash { get; private set; }

    public byte[]? PreviousRefreshTokenHash { get; private set; }
#pragma warning restore CA1819

    public DateTimeOffset? RotatedAt { get; private set; }

    public DateTimeOffset? RefreshExpiresAt { get; private set; }

    public DateTimeOffset LastActivityAt { get; private set; }

    public DateTimeOffset? RevokedAt { get; private set; }

    public string? RevokeReason { get; private set; }

    public string? PushToken { get; private set; }

    public PushProvider? PushProvider { get; private set; }

    public DateTimeOffset? PushTokenUpdatedAt { get; private set; }

    /// <summary>
    /// A 'login as' session: the Super Admin's, bound to one company, without a refresh token; <see cref="RefreshExpiresAt"/>
    /// is its absolute end.
    /// </summary>
    public static UserSession ForImpersonation(
        Guid userId, Guid companyId, string deviceName, DevicePlatform platform, DateTimeOffset now, DateTimeOffset expiresAt, IPAddress? address, string? userAgent) =>
        new(userId, null, deviceName, platform, now)
        {
            ImpersonatedCompanyId = companyId,
            RefreshExpiresAt = expiresAt,
            IpAddress = address,
            UserAgent = userAgent is { Length: > 512 } agent ? agent[..512] : userAgent,
        };

    public void SetRefreshToken(byte[] hash, DateTimeOffset expiresAt)
    {
        RefreshTokenHash = hash;
        RefreshExpiresAt = expiresAt;
    }

    public void SetPushToken(string token, PushProvider provider, DateTimeOffset now)
    {
        PushToken = token;
        PushProvider = provider;
        PushTokenUpdatedAt = now;
    }
}
