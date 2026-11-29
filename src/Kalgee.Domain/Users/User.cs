using Kalgee.Domain.Access;
using Kalgee.Domain.Common;
namespace Kalgee.Domain.Users;

public enum RoleKind
{
    SuperAdmin,
    CompanyAdmin,
    Staff,
}

public enum UserStatus
{
    Invited,
    Active,
    Inactive,
}

/// <summary>
/// A person who signs in (TS-002). Company users carry <see cref="CompanyId"/>; the Super Admin has none.
/// Email and mobile are stored normalised and are unique platform-wide.
/// </summary>
public sealed class User : AuditedEntity
{
    /// <summary>Failed sign-ins before the account is locked (REQ-NFR-002).</summary>
    public const int MaxFailedLogins = 5;

    /// <summary>How long the account stays locked (OQ-T2).</summary>
    public static readonly TimeSpan LockoutDuration = TimeSpan.FromMinutes(15);

    private User(Guid? companyId, RoleKind roleKind, string fullName, string email, string? mobile, UserStatus status)
    {
        CompanyId = companyId;
        RoleKind = roleKind;
        FullName = fullName;
        Email = email;
        Mobile = mobile;
        Status = status;
    }

    public Guid? CompanyId { get; private set; }

    public RoleKind RoleKind { get; private set; }

    public string FullName { get; private set; }

    public string Email { get; private set; }

    public string? Mobile { get; private set; }

    [AuditMasked]
    public string? PasswordHash { get; private set; }

    public UserStatus Status { get; private set; }

    [NotAudited]
    public int FailedLoginCount { get; private set; }

    [NotAudited]
    public DateTimeOffset? LockoutUntil { get; private set; }

    [NotAudited]
    public DateTimeOffset? LastFailedLoginAt { get; private set; }

    [NotAudited]
    public DateTimeOffset? LastLoginAt { get; private set; }

    public DateTimeOffset? PasswordChangedAt { get; private set; }

    /// <summary>The platform role of a Company Admin (level 1); null for everyone else.</summary>
    public Guid? AdminRoleId { get; private set; }

    public Guid? PhotoFileId { get; private set; }

    /// <summary>The platform owner: no company. Email and mobile must already be normalised.</summary>
    public static User CreateSuperAdmin(string fullName, string email, string? mobile = null) =>
        new(null, RoleKind.SuperAdmin, fullName, email, mobile, UserStatus.Active);

    /// <summary>A Company Admin or staff member of one company, invited until the first password is set.</summary>
    public static User CreateCompanyUser(Guid companyId, RoleKind roleKind, string fullName, string email, string? mobile = null)
    {
        if (roleKind == RoleKind.SuperAdmin)
        {
            throw new ArgumentException("A company user cannot be the Super Admin.", nameof(roleKind));
        }

        if (companyId == Guid.Empty)
        {
            throw new ArgumentException("A company user needs a company.", nameof(companyId));
        }

        return new User(companyId, roleKind, fullName, email, mobile, UserStatus.Invited)
        {
            AdminRoleId = roleKind == RoleKind.CompanyAdmin ? AdminRole.FullAccessId : null,
        };
    }

    public bool IsLockedOut(DateTimeOffset now) => LockoutUntil is { } until && until > now;

    /// <summary>Seconds left of the lock (at least 1 while locked, 0 when not locked).</summary>
    public int LockoutSecondsLeft(DateTimeOffset now) =>
        LockoutUntil is { } until && until > now ? Math.Max(1, (int)Math.Ceiling((until - now).TotalSeconds)) : 0;

    /// <summary>
    /// Counts a failed attempt; the fifth one locks the account. Returns true when this call locked it. The count starts again
    /// after an expired lock, or when the last failure is <see cref="LockoutDuration"/> old: the same rule as for unknown
    /// identifiers, so the lockout answer does not reveal which accounts exist (SEC-BE-002).
    /// </summary>
    public bool RegisterFailedLogin(DateTimeOffset now)
    {
        if (LockoutUntil <= now || LastFailedLoginAt <= now - LockoutDuration)
        {
            ClearFailedLogins();
        }

        LastFailedLoginAt = now;
        FailedLoginCount++;
        if (FailedLoginCount < MaxFailedLogins)
        {
            return false;
        }

        LockoutUntil = now + LockoutDuration;
        return true;
    }

    public void RegisterSuccessfulLogin(DateTimeOffset now)
    {
        ClearFailedLogins();
        LastLoginAt = now;
    }

    /// <summary>Stores a new password hash and clears the lock; with <paramref name="activateInvited"/> an invited user becomes active.</summary>
    public void SetPassword(string passwordHash, DateTimeOffset now, bool activateInvited = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(passwordHash);
        PasswordHash = passwordHash;
        PasswordChangedAt = now;
        ClearFailedLogins();
        if (activateInvited && Status == UserStatus.Invited)
        {
            Status = UserStatus.Active;
        }
    }

    /// <summary>Removes the password (reset of the credentials by the Super Admin): no sign-in until a new one is set by link.</summary>
    public void ClearPassword(DateTimeOffset now)
    {
        PasswordHash = null;
        PasswordChangedAt = now;
        ClearFailedLogins();
    }

    /// <summary>Replaces the hash after a successful sign-in when the hashing parameters changed (the password itself is unchanged).</summary>
    public void UpgradePasswordHash(string passwordHash)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(passwordHash);
        PasswordHash = passwordHash;
    }

    public void Activate() => Status = UserStatus.Active;

    public void Deactivate() => Status = UserStatus.Inactive;

    /// <summary>Re-activates a deactivated user; without a password the user is invited again.</summary>
    public void Reactivate() => Status = PasswordHash is null ? UserStatus.Invited : UserStatus.Active;

    public void Rename(string fullName) => FullName = fullName;

    /// <summary>The address must already be normalised.</summary>
    public void ChangeEmail(string email) => Email = email;

    /// <summary>The number must already be normalised.</summary>
    public void ChangeMobile(string? mobile) => Mobile = mobile;

    public void SetPhoto(Guid? fileId) => PhotoFileId = fileId;

    public void AssignAdminRole(Guid adminRoleId)
    {
        if (RoleKind != RoleKind.CompanyAdmin)
        {
            throw new InvalidOperationException("Only a Company Admin has an admin role.");
        }

        AdminRoleId = adminRoleId;
    }

    /// <summary>Forgets the failed attempts and lifts the lock: only after the password was proven or replaced.</summary>
    public void ClearFailedLogins()
    {
        FailedLoginCount = 0;
        LockoutUntil = null;
        LastFailedLoginAt = null;
    }
}
