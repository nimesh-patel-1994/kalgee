using System.Text.Json.Serialization;

using Kalgee.Domain.Users;

namespace Kalgee.Application.Auth.Dtos;

// Request and response shapes of the /v1/auth and /v1/devices operations; names and fields follow docs/api-contract.yaml
// (the "Dto" suffix is trimmed in the OpenAPI schema id).

public enum ClientType
{
    Web,
    Mobile,
}

public sealed record DeviceInfo(string Name, string? AppVersion = null, string? PushToken = null, PushProvider? PushProvider = null)
{
    /// <summary>Required in the JSON, so a missing value is refused instead of being read as the first enum member.</summary>
    public required DevicePlatform Platform { get; init; }
}

public sealed record LoginRequest(string Identifier, string Password, DeviceInfo Device)
{
    public required ClientType ClientType { get; init; }
}

public sealed record RefreshRequest(string? RefreshToken = null);

public sealed record ForgotPasswordRequest(string Identifier);

public sealed record ResetPasswordRequest(string Token, string NewPassword);

public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword);

public sealed record PushTokenRequest(string Token)
{
    public required PushProvider Provider { get; init; }
}

/// <summary>Contract enum <c>CompanyStatus</c>; <c>expired</c> is set by the subscription jobs from WB-1.2.1.</summary>
public enum CompanyStatusDto
{
    Trial,
    Active,
    Expired,
    Suspended,
}

// Init properties rather than constructor parameters mark what the contract does not list as required.

public sealed record MeCompanyDto
{
    public Guid Id { get; init; }

    public string Name { get; init; } = string.Empty;

    public CompanyStatusDto Status { get; init; }

    public Guid? LogoFileId { get; init; }
}

public sealed record MeImpersonationDto(Guid CompanyId, string CompanyName, DateTimeOffset ExpiresAt);

/// <summary>Contract schema <c>Me</c>: the signed-in user as shown in the shell.</summary>
public sealed record MeDto(Guid Id, string FullName, string Email, RoleKind RoleKind)
{
    public string? Mobile { get; init; }

    public Guid? PhotoFileId { get; init; }

    public MeCompanyDto? Company { get; init; }

    public MeImpersonationDto? Impersonation { get; init; }

    public long Version { get; init; }
}

/// <summary>Contract schema <c>TokenResponse</c>. The refresh token is in the body only for mobile clients; web gets it as a cookie.</summary>
public sealed record TokenResponseDto(
    string AccessToken,
    DateTimeOffset AccessTokenExpiresAt,
    Guid SessionId,
    int IdleTimeoutMinutes,
    MeDto User)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? RefreshToken { get; init; }

    public DateTimeOffset? RefreshTokenExpiresAt { get; init; }
}

/// <summary>Result of sign-in or refresh: the response body plus the refresh token for the web cookie.</summary>
public sealed record AuthResult(TokenResponseDto Response, string RefreshToken, DateTimeOffset RefreshTokenExpiresAt, bool IsWeb);

/// <summary>Contract schema <c>Session</c>: one signed-in device.</summary>
public sealed record SessionDto(
    Guid Id,
    string DeviceName,
    DevicePlatform Platform,
    DateTimeOffset CreatedAt,
    DateTimeOffset LastActivityAt,
    bool Current)
{
    public string? AppVersion { get; init; }

    public bool HasPushToken { get; init; }
}
