using Kalgee.Application.Access;
using Kalgee.Application.Audit;
using Kalgee.Application.Auth;
using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Application.Users;
using Kalgee.Domain.Users;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Companies;

/// <summary>The single Company Admin of a company, managed by the Super Admin (TS-005 step 7).</summary>
[AllowCrossTenantQuery("Platform service for the Super Admin: finds and changes the Admin user of any company.")]
public sealed class CompanyAdminService
{
    private readonly IAppDbContext _db;
    private readonly IClock _clock;
    private readonly UserAccountService _accounts;
    private readonly PasswordService _passwords;
    private readonly PermissionService _permissions;
    private readonly SessionRevoker _revoker;
    private readonly IAuditWriter _events;
    private readonly CompanyService _companies;

    public CompanyAdminService(
        IAppDbContext db,
        IClock clock,
        UserAccountService accounts,
        PasswordService passwords,
        PermissionService permissions,
        SessionRevoker revoker,
        IAuditWriter events,
        CompanyService companies)
    {
        _db = db;
        _clock = clock;
        _accounts = accounts;
        _passwords = passwords;
        _permissions = permissions;
        _revoker = revoker;
        _events = events;
        _companies = companies;
    }

    public async Task<CompanyAdminDto> GetAsync(Guid companyId, CancellationToken cancellationToken)
    {
        var admin = await Admins(companyId).AsNoTracking().FirstOrDefaultAsync(cancellationToken) ?? throw new NotFoundException();
        var roleName = await _db.AdminRoles.Where(r => r.Id == admin.AdminRoleId).Select(r => r.Name).FirstOrDefaultAsync(cancellationToken);
        return new CompanyAdminDto(admin.Id, companyId, admin.FullName, admin.Email, admin.Status, admin.AdminRoleId!.Value, admin.Version)
        {
            Mobile = admin.Mobile,
            AdminRoleName = roleName,
            LastLoginAt = admin.LastLoginAt,
        };
    }

    public async Task<CompanyAdminDto> CreateAsync(Guid companyId, CompanyAdminCreateRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        await _companies.FindOpenToChangeAsync(companyId, cancellationToken);
        await EnsureAdminRoleAsync(request.AdminRoleId, cancellationToken);
        await ThrowIfAdminExistsAsync(companyId, cancellationToken);

        User admin;
        try
        {
            await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);
            admin = await _accounts.CreateCompanyUserAsync(
                companyId,
                RoleKind.CompanyAdmin,
                request.FullName,
                request.Email,
                request.Mobile,
                created => created.AssignAdminRole(request.AdminRoleId),
                cancellationToken);
            // The staff of the company are limited to what the Admin holds.
            await _permissions.BumpVersionAsync([companyId], cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is DbUpdateException or ConflictException)
        {
            // The unique index ux_users_company_admin decides between concurrent creates: the loser is told why.
            await ThrowIfAdminExistsAsync(companyId, cancellationToken);
            throw;
        }

        await _passwords.SendInviteAsync(admin.Id, cancellationToken);
        return await GetAsync(companyId, cancellationToken);
    }

    public async Task<CompanyAdminDto> UpdateAsync(Guid companyId, CompanyAdminUpdateRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        await _companies.FindOpenToChangeAsync(companyId, cancellationToken);
        var admin = await Admins(companyId).FirstOrDefaultAsync(cancellationToken) ?? throw new NotFoundException();
        RowVersion.Ensure(admin, request.Version);
        var oldEmail = admin.Email;
        UserAccountService.ApplyContact(admin, request.FullName, request.Email, request.HasMobile, request.Mobile);

        var roleChanged = request.AdminRoleId is { } wanted && wanted != admin.AdminRoleId;
        if (roleChanged)
        {
            await EnsureAdminRoleAsync(request.AdminRoleId!.Value, cancellationToken);
            admin.AssignAdminRole(request.AdminRoleId.Value);
        }

        await _accounts.ThrowIfTakenAsync(admin, cancellationToken);
        // The user row is written on every edit, so its version always moves.
        _db.Entry(admin).Property(u => u.FullName).IsModified = true;
        var emailChanged = admin.Email != oldEmail;
        var now = _clock.UtcNow;
        try
        {
            await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);
            await _db.SaveChangesAsync(cancellationToken);
            if (roleChanged)
            {
                await _permissions.BumpVersionAsync([companyId], cancellationToken);
            }

            if (emailChanged)
            {
                // Links sent to the old address stop working.
                await _db.PasswordResetTokens.Where(t => t.UserId == admin.Id && t.UsedAt == null)
                    .ExecuteUpdateAsync(s => s.SetProperty(t => t.UsedAt, now), cancellationToken);
            }

            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (ex is not DbUpdateConcurrencyException)
        {
            // The unique indexes are the real guard against an identifier taken meanwhile.
            await _accounts.ThrowIfTakenAsync(admin, cancellationToken);
            throw;
        }

        if (emailChanged && admin.Status == UserStatus.Invited)
        {
            await _passwords.SendInviteAsync(admin.Id, cancellationToken);
        }

        return await GetAsync(companyId, cancellationToken);
    }

    /// <summary>The old password is refused from now on, every session ends and a set-password link is emailed (AC REQ-005 #3).</summary>
    public async Task ResetCredentialsAsync(Guid companyId, CancellationToken cancellationToken)
    {
        await _companies.FindOpenToChangeAsync(companyId, cancellationToken);
        var admin = await Admins(companyId).FirstOrDefaultAsync(cancellationToken) ?? throw new NotFoundException();
        var now = _clock.UtcNow;
        await using (var transaction = await _db.Database.BeginTransactionAsync(cancellationToken))
        {
            await _db.SaveUserAsync(admin, u => u.ClearPassword(now), cancellationToken);
            await _revoker.RevokeAsync(s => s.UserId == admin.Id, UserSession.ReasonCredentialsReset, cancellationToken);
            await _events.WriteAsync(new SecurityEvent(SecurityEvents.CredentialsReset, admin.Id, companyId), cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        // Again after the commit: a request during the transaction may have cached the old session state.
        await _revoker.EvictAsync(s => s.UserId == admin.Id, cancellationToken);
        await _passwords.SendNewPasswordLinkAsync(admin.Id, cancellationToken);
    }

    private IQueryable<User> Admins(Guid companyId) =>
        _db.Users.IgnoreQueryFilters().Where(u => u.CompanyId == companyId && u.RoleKind == RoleKind.CompanyAdmin);

    private async Task ThrowIfAdminExistsAsync(Guid companyId, CancellationToken cancellationToken)
    {
        if (await Admins(companyId).AnyAsync(cancellationToken))
        {
            throw new ConflictException(CompanyProblemCodes.CompanyAdminExists, "This company already has a Company Admin.");
        }
    }

    private async Task EnsureAdminRoleAsync(Guid adminRoleId, CancellationToken cancellationToken)
    {
        if (!await _db.AdminRoles.AnyAsync(r => r.Id == adminRoleId, cancellationToken))
        {
            throw new NotFoundException("The admin role was not found.");
        }
    }
}
