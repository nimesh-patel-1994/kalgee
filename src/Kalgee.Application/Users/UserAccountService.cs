using Kalgee.Application.Auth;
using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Domain.Users;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Users;

/// <summary>
/// Creates user accounts with normalised, platform-wide unique identifiers (TS-002 step 1). Used by the Super Admin seeder
/// now and by the staff and Company Admin services from WB-1.1.3.
/// </summary>
[AllowCrossTenantQuery("Email and mobile are unique across all companies, so the duplicate check reads every user (TS-002 step 1).")]
public sealed class UserAccountService
{
    private readonly IAppDbContext _db;
    private readonly IClock _clock;
    private readonly IPasswordHasher _hasher;

    public UserAccountService(IAppDbContext db, IClock clock, IPasswordHasher hasher)
    {
        _db = db;
        _clock = clock;
        _hasher = hasher;
    }

    /// <summary>The platform owner, active at once with the given password.</summary>
    public async Task<User> CreateSuperAdminAsync(string fullName, string email, string password, CancellationToken cancellationToken)
    {
        var normalisedEmail = NormaliseEmail(email);
        if (PasswordPolicy.Check(password, normalisedEmail, null) is { } reason)
        {
            throw new ValidationFailedException("password", reason);
        }

        var user = User.CreateSuperAdmin(NormaliseName(fullName), normalisedEmail);
        user.SetPassword(_hasher.Hash(password), _clock.UtcNow);
        return await AddAsync(user, cancellationToken);
    }

    /// <summary>A Company Admin or staff member, invited (no password yet).</summary>
    public Task<User> CreateCompanyUserAsync(Guid companyId, RoleKind roleKind, string fullName, string email, string? mobile, CancellationToken cancellationToken) =>
        CreateCompanyUserAsync(companyId, roleKind, fullName, email, mobile, null, cancellationToken);

    /// <param name="configure">Adds what must be saved together with the new user (roles, photo).</param>
    public async Task<User> CreateCompanyUserAsync(Guid companyId, RoleKind roleKind, string fullName, string email, string? mobile, Action<User>? configure, CancellationToken cancellationToken)
    {
        var user = User.CreateCompanyUser(companyId, roleKind, NormaliseName(fullName), NormaliseEmail(email), NormaliseMobile(mobile));
        configure?.Invoke(user);
        return await AddAsync(user, cancellationToken);
    }

    /// <summary>Applies the given contact changes, normalised, to a user; null name or email means unchanged.</summary>
    public static void ApplyContact(User user, string? fullName, string? email, bool changeMobile, string? mobile)
    {
        ArgumentNullException.ThrowIfNull(user);
        if (fullName is not null)
        {
            user.Rename(NormaliseName(fullName));
        }

        if (email is not null)
        {
            user.ChangeEmail(NormaliseEmail(email));
        }

        if (changeMobile)
        {
            user.ChangeMobile(NormaliseMobile(mobile));
        }
    }

    private async Task<User> AddAsync(User user, CancellationToken cancellationToken)
    {
        await ThrowIfTakenAsync(user, cancellationToken);
        _db.Users.Add(user);
        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            // The unique indexes are the real guard: a concurrent create won between the check and the insert.
            _db.Entry(user).State = EntityState.Detached;
            await ThrowIfTakenAsync(user, cancellationToken);
            throw;
        }

        return user;
    }

    /// <summary>409 when another user on the platform has this email or mobile.</summary>
    public async Task ThrowIfTakenAsync(User user, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);
        var users = _db.Users.IgnoreQueryFilters().AsNoTracking().Where(u => u.Id != user.Id);
        if (await users.AnyAsync(u => u.Email == user.Email, cancellationToken))
        {
            throw new ConflictException(AuthProblemCodes.EmailTaken, "This email address is already used by another user.");
        }

        if (user.Mobile is { } mobile && await users.AnyAsync(u => u.Mobile == mobile, cancellationToken))
        {
            throw new ConflictException(AuthProblemCodes.MobileTaken, "This mobile number is already used by another user.");
        }
    }

    private static string? NormaliseMobile(string? mobile) =>
        string.IsNullOrWhiteSpace(mobile)
            ? null
            : MobileNumber.Normalize(mobile) ?? throw new ValidationFailedException("mobile", "Enter a 10-digit Indian mobile number.");

    private static string NormaliseEmail(string email) =>
        EmailAddress.Normalize(email) ?? throw new ValidationFailedException("email", "Enter a valid email address.");

    private static string NormaliseName(string fullName)
    {
        var name = (fullName ?? string.Empty).Trim();
        return name.Length is >= 1 and <= 120 ? name : throw new ValidationFailedException("fullName", "The name must have 1 to 120 characters.");
    }
}
