using Kalgee.Domain.Common;
using Kalgee.Domain.Tax;

namespace Kalgee.Domain.Companies;

public enum CompanyStatus
{
    Trial,
    Active,
    Expired,
    Suspended,
}

/// <summary>Who changed a company's status; only a suspension by the subscription is lifted by it (TS-008 step 5).</summary>
public enum StatusChangeSource
{
    Manual,
    Subscription,
    Offboarding,
}

/// <summary>The editable profile of a company (TS-005 step 1), already validated and normalised by the caller.</summary>
public sealed record CompanyProfile(
    string Name,
    string AddressLine1,
    string? AddressLine2,
    string City,
    string Pincode,
    string ContactEmail,
    string ContactPhone,
    string Currency = CompanyProfile.DefaultCurrency,
    string Timezone = CompanyProfile.DefaultTimezone,
    int FyStartMonth = CompanyProfile.DefaultFyStartMonth,
    Guid? LogoFileId = null)
{
    public const string DefaultCurrency = "INR";
    public const string DefaultTimezone = "Asia/Kolkata";
    public const int DefaultFyStartMonth = 4;
}

/// <summary>Tenant root (TS-005): profile, GSTIN and PAN, status and soft delete.</summary>
public sealed class Company : AuditedEntity
{
    public Company(CompanyProfile profile, Gstin gstin, CompanyStatus status)
    {
        Apply(profile);
        Register(gstin);
        Status = status;
    }

    // For EF Core.
    private Company()
    {
    }

    public string Name { get; private set; } = string.Empty;

    public Guid? LogoFileId { get; private set; }

    public string Gstin { get; private set; } = string.Empty;

    public string Pan { get; private set; } = string.Empty;

    /// <summary>Characters 1 and 2 of the GSTIN; drives the place of supply (TS-014).</summary>
    public string StateCode { get; private set; } = string.Empty;

    public string AddressLine1 { get; private set; } = string.Empty;

    public string? AddressLine2 { get; private set; }

    public string City { get; private set; } = string.Empty;

    public string Pincode { get; private set; } = string.Empty;

    public string ContactEmail { get; private set; } = string.Empty;

    public string ContactPhone { get; private set; } = string.Empty;

    public string Currency { get; private set; } = CompanyProfile.DefaultCurrency;

    public string Timezone { get; private set; } = CompanyProfile.DefaultTimezone;

    public int FyStartMonth { get; private set; } = CompanyProfile.DefaultFyStartMonth;

    public CompanyStatus Status { get; private set; }

    /// <summary>Set by the soft delete; the row stays until offboarding (WB-1.2.4).</summary>
    public DateTimeOffset? DeletedAt { get; private set; }

    /// <summary>Set by the offboarding purge alone: only the name, the GSTIN and what invoices refer to are left.</summary>
    public DateTimeOffset? PurgedAt { get; private set; }

    /// <summary>Bumped on every role, assignment or admin-role change; part of the permission cache key (TS-003 step 5).</summary>
    [NotAudited]
    public int PermissionsVersion { get; private set; }

    public CompanyProfile Profile => new(
        Name, AddressLine1, AddressLine2, City, Pincode, ContactEmail, ContactPhone, Currency, Timezone, FyStartMonth, LogoFileId);

    public void Apply(CompanyProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        Name = profile.Name;
        AddressLine1 = profile.AddressLine1;
        AddressLine2 = profile.AddressLine2;
        City = profile.City;
        Pincode = profile.Pincode;
        ContactEmail = profile.ContactEmail;
        ContactPhone = profile.ContactPhone;
        Currency = profile.Currency;
        Timezone = profile.Timezone;
        FyStartMonth = profile.FyStartMonth;
        LogoFileId = profile.LogoFileId;
    }

    /// <summary>Sets or corrects the GSTIN; the PAN and the state code come from it, so the three always agree.</summary>
    public void Register(Gstin gstin)
    {
        ArgumentNullException.ThrowIfNull(gstin);
        Gstin = gstin.Value;
        Pan = gstin.Pan;
        StateCode = gstin.StateCode;
    }

    /// <param name="suspendedBy">Who suspended the company, when it is suspended; a manual suspension may follow the subscription's.</param>
    /// <returns>False when the company is already suspended by someone else.</returns>
    public bool TrySuspend(StatusChangeSource? suspendedBy = null)
    {
        if (Status == CompanyStatus.Suspended && suspendedBy != StatusChangeSource.Subscription)
        {
            return false;
        }

        Status = CompanyStatus.Suspended;
        return true;
    }

    /// <summary>Offboarding suspends in any status; neither the subscription nor a payment lifts it.</summary>
    public void SuspendForOffboarding() => Status = CompanyStatus.Suspended;

    /// <param name="previous">The status to return to: the one of the subscription, else the one held before the suspension.</param>
    /// <returns>False when the company is not suspended.</returns>
    public bool TryReactivate(CompanyStatus previous)
    {
        if (Status != CompanyStatus.Suspended || previous == CompanyStatus.Suspended)
        {
            return false;
        }

        Status = previous;
        return true;
    }

    /// <summary>Takes the status that follows from the subscription.</summary>
    /// <param name="suspendedBy">Who suspended the company, when it is suspended.</param>
    /// <returns>False when nothing changes: the status is already there, or someone else's suspension stands.</returns>
    public bool TryFollowSubscription(CompanyStatus target, StatusChangeSource? suspendedBy)
    {
        if (Status == target || (Status == CompanyStatus.Suspended && suspendedBy != StatusChangeSource.Subscription))
        {
            return false;
        }

        Status = target;
        return true;
    }

    public void Delete(DateTimeOffset now) => DeletedAt ??= now;
}
