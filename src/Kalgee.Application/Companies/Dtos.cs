using System.Text.Json.Serialization;

using Kalgee.Application.Auth.Dtos;
using Kalgee.Domain.Companies;
using Kalgee.Domain.Users;

namespace Kalgee.Application.Companies;

// Shapes of the platform company operations in docs/api-contract.yaml.

public sealed record AddressDto(string Line1, string City, string Pincode, string? Line2 = null);

public enum InitialCompanyStatus
{
    Trial,
    Active,
}

public enum CompanyStatusAction
{
    Suspend,
    Reactivate,
}

public sealed record CompanyCreateRequest(
    string Name,
    string Gstin,
    string Pan,
    AddressDto Address,
    string ContactEmail,
    string ContactPhone,
    Guid? LogoFileId = null,
    string? Currency = null,
    string? Timezone = null,
    int? FyStartMonth = null,
    InitialCompanyStatus? InitialStatus = null);

/// <summary>A field left out stays as it is; <c>logoFileId</c> sent as null removes the logo.</summary>
public sealed record CompanyUpdateRequest
{
    private Guid? _logoFileId;

    public required long Version { get; init; }

    public string? Name { get; init; }

    public Guid? LogoFileId
    {
        get => _logoFileId;
        set
        {
            _logoFileId = value;
            HasLogoFileId = true;
        }
    }

    public string? Gstin { get; init; }

    public string? Pan { get; init; }

    public AddressDto? Address { get; init; }

    public string? ContactEmail { get; init; }

    public string? ContactPhone { get; init; }

    public string? Currency { get; init; }

    public string? Timezone { get; init; }

    public int? FyStartMonth { get; init; }

    [JsonIgnore]
    public bool HasLogoFileId { get; private set; }
}

public sealed record CompanySummaryDto(Guid Id, string Name, string Gstin, CompanyStatusDto Status, string StateCode)
{
    public string? AdminName { get; init; }

    public DateTimeOffset CreatedAt { get; init; }

    public bool Deleted { get; init; }
}

public sealed record CompanyDto(
    Guid Id,
    string Name,
    string Gstin,
    CompanyStatusDto Status,
    string StateCode,
    string Pan,
    AddressDto Address,
    string ContactEmail,
    string ContactPhone,
    string Currency,
    string Timezone,
    int FyStartMonth,
    long Version)
{
    public string? AdminName { get; init; }

    public DateTimeOffset CreatedAt { get; init; }

    public bool Deleted { get; init; }

    public string? StateName { get; init; }

    public Guid? LogoFileId { get; init; }

    public bool HasAdmin { get; init; }

    public DateTimeOffset UpdatedAt { get; init; }
}

public sealed record CompanyStatusChangeRequest(string Reason)
{
    public required CompanyStatusAction Action { get; init; }

    public long? Version { get; init; }
}

public sealed record CompanyStatusHistoryEntryDto(Guid Id, CompanyStatusDto ToStatus, string Reason, DateTimeOffset ChangedAt)
{
    /// <summary>Left out of the first entry, written when the company was created.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public CompanyStatusDto? FromStatus { get; init; }

    public Guid? ChangedBy { get; init; }

    public string? ChangedByName { get; init; }
}

public sealed record CompanyAdminCreateRequest(string FullName, string Email, Guid AdminRoleId, string? Mobile = null);

/// <summary>A field left out stays as it is; <c>mobile</c> sent as null is removed.</summary>
public sealed record CompanyAdminUpdateRequest
{
    private string? _mobile;

    public required long Version { get; init; }

    public string? FullName { get; init; }

    public string? Email { get; init; }

    public Guid? AdminRoleId { get; init; }

    public string? Mobile
    {
        get => _mobile;
        set
        {
            _mobile = value;
            HasMobile = true;
        }
    }

    [JsonIgnore]
    public bool HasMobile { get; private set; }
}

public sealed record CompanyAdminDto(Guid Id, Guid CompanyId, string FullName, string Email, UserStatus Status, Guid AdminRoleId, long Version)
{
    public string? Mobile { get; init; }

    public string? AdminRoleName { get; init; }

    public DateTimeOffset? LastLoginAt { get; init; }
}

public sealed record ImpersonationStartRequest(string Reason);

public sealed record ImpersonationTokenDto(string AccessToken, DateTimeOffset ExpiresAt, Guid CompanyId, string CompanyName);

public sealed record CompanyUsageDto(int Users, int Products, int OrdersThisMonth, long StorageBytes)
{
    /// <summary>Plan maximums; null when there is no subscription or the plan sets no limit.</summary>
    public int? MaxStaff { get; init; }

    public int? MaxProducts { get; init; }

    public int? MaxOrdersPerMonth { get; init; }
}

/// <summary>The contract names of the company statuses.</summary>
public static class CompanyStatusMapping
{
    public static CompanyStatusDto ToDto(this CompanyStatus status) => status switch
    {
        CompanyStatus.Trial => CompanyStatusDto.Trial,
        CompanyStatus.Active => CompanyStatusDto.Active,
        CompanyStatus.Expired => CompanyStatusDto.Expired,
        CompanyStatus.Suspended => CompanyStatusDto.Suspended,
        _ => throw new ArgumentOutOfRangeException(nameof(status)),
    };
}
