using System.Linq.Expressions;

using Kalgee.Application.Access;
using Kalgee.Application.Auth;
using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Application.Common.Paging;
using Kalgee.Application.Files;
using Kalgee.Application.Limits;
using Kalgee.Application.Users;
using Kalgee.Domain.Access;
using Kalgee.Domain.Users;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Staff;

public sealed record StaffQuery(int? Page, int? PageSize, string? Q, string? Status, Guid? RoleId, string? Sort);

/// <summary>
/// Staff users of the company (TS-003 step 8). Nobody manages their own account here. A caller who is not the Company Admin
/// can only manage staff whose permissions they hold themselves, and only give roles within their own permissions.
/// </summary>
public sealed class StaffService
{
    private static readonly Dictionary<string, Expression<Func<User, object?>>> SortFields = new()
    {
        ["fullName"] = u => u.FullName,
        ["createdAt"] = u => u.CreatedAt,
    };

    private readonly IAppDbContext _db;
    private readonly IClock _clock;
    private readonly ITenantContext _tenant;
    private readonly ICurrentUser _currentUser;
    private readonly PermissionService _permissions;
    private readonly UserAccountService _accounts;
    private readonly PasswordService _passwords;
    private readonly SessionRevoker _revoker;
    private readonly FileService _files;
    private readonly ILimitService _limits;

    public StaffService(
        IAppDbContext db,
        IClock clock,
        ITenantContext tenant,
        ICurrentUser currentUser,
        PermissionService permissions,
        UserAccountService accounts,
        PasswordService passwords,
        SessionRevoker revoker,
        FileService files,
        ILimitService limits)
    {
        _db = db;
        _clock = clock;
        _tenant = tenant;
        _currentUser = currentUser;
        _permissions = permissions;
        _accounts = accounts;
        _passwords = passwords;
        _revoker = revoker;
        _files = files;
        _limits = limits;
    }

    public async Task<PageResult<StaffSummaryDto>> ListAsync(StaffQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var page = PageRequest.Create(query.Page, query.PageSize);
        var sort = SortSpec<User>.Parse(query.Sort, SortFields, "fullName");
        var staff = _db.Users.Where(u => u.RoleKind == RoleKind.Staff);
        if (!string.IsNullOrEmpty(query.Status))
        {
            UserStatus wanted = query.Status switch
            {
                "invited" => UserStatus.Invited,
                "active" => UserStatus.Active,
                "inactive" => UserStatus.Inactive,
                _ => throw new ValidationFailedException("status", "status must be invited, active or inactive."),
            };
            staff = staff.Where(u => u.Status == wanted);
        }

        if (query.RoleId is { } roleId)
        {
            staff = staff.Where(u => _db.UserRoles.Any(r => r.UserId == u.Id && r.RoleId == roleId));
        }

        if (SearchTerm.Parse(query.Q) is { } term)
        {
#pragma warning disable CA1304, CA1311, CA1862 // translated to SQL lower()
            staff = staff.Where(u => u.FullName.ToLower().Contains(term) || u.Email.Contains(term) || (u.Mobile != null && u.Mobile.Contains(term)));
#pragma warning restore CA1304, CA1311, CA1862
        }

        var result = await staff.ToPageResultAsync(
            page,
            sort,
            u => new { u.Id, u.FullName, u.Email, u.Status, u.Mobile, u.LastLoginAt },
            cancellationToken);
        var roles = await RolesOfAsync([.. result.Items.Select(i => i.Id)], cancellationToken);
        var items = result.Items
            .Select(u => new StaffSummaryDto(u.Id, u.FullName, u.Email, u.Status, [.. roles[u.Id]]) { Mobile = u.Mobile, LastLoginAt = u.LastLoginAt })
            .ToList();
        return new PageResult<StaffSummaryDto>(items, result.Page, result.PageSize, result.TotalCount, result.HasNextPage);
    }

    public async Task<StaffDto> GetAsync(Guid userId, CancellationToken cancellationToken)
    {
        var user = await _db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId && u.RoleKind == RoleKind.Staff, cancellationToken)
            ?? throw new NotFoundException();
        var roles = await RolesOfAsync([userId], cancellationToken);
        return new StaffDto(user.Id, user.FullName, user.Email, user.Status, [.. roles[userId]], user.Version)
        {
            Mobile = user.Mobile,
            LastLoginAt = user.LastLoginAt,
            PhotoFileId = user.PhotoFileId,
            CreatedAt = user.CreatedAt,
            UpdatedAt = user.UpdatedAt,
        };
    }

    public async Task<StaffDto> CreateAsync(StaffCreateRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var companyId = _tenant.CompanyId ?? throw new ForbiddenException();
        var roleIds = await ResolveRolesAsync(request.RoleIds, cancellationToken);
        await EnsureGrantableAsync(roleIds, cancellationToken);
        await EnsurePhotoAsync(request.PhotoFileId, companyId, cancellationToken);

        User user;
        await using (var transaction = await _db.Database.BeginTransactionAsync(cancellationToken))
        {
            await _limits.EnsureCanCreateStaffAsync(cancellationToken);
            user = await _accounts.CreateCompanyUserAsync(
                companyId,
                RoleKind.Staff,
                request.FullName,
                request.Email,
                request.Mobile,
                created =>
                {
                    created.SetPhoto(request.PhotoFileId);
                    _db.UserRoles.AddRange(roleIds.Select(roleId => new UserRole(companyId, created.Id, roleId)));
                },
                cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        await _passwords.SendInviteAsync(user.Id, cancellationToken);
        return await GetAsync(user.Id, cancellationToken);
    }

    public async Task<StaffDto> UpdateAsync(Guid userId, StaffUpdateRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var companyId = _tenant.CompanyId ?? throw new ForbiddenException();
        var user = await FindManageableAsync(userId, request.Version, cancellationToken);
        var oldEmail = user.Email;
        UserAccountService.ApplyContact(user, request.FullName, request.Email, request.HasMobile, request.Mobile);

        if (request.HasPhotoFileId && request.PhotoFileId != user.PhotoFileId)
        {
            await EnsurePhotoAsync(request.PhotoFileId, companyId, cancellationToken);
            user.SetPhoto(request.PhotoFileId);
        }

        var rolesChanged = false;
        if (request.RoleIds is not null)
        {
            var wanted = await ResolveRolesAsync(request.RoleIds, cancellationToken);
            var current = await _db.UserRoles.Where(r => r.UserId == userId).ToListAsync(cancellationToken);
            var added = wanted.Except(current.Select(r => r.RoleId)).ToList();
            var removed = current.Where(r => !wanted.Contains(r.RoleId)).ToList();
            await EnsureGrantableAsync(added, cancellationToken);
            _db.UserRoles.RemoveRange(removed);
            _db.UserRoles.AddRange(added.Select(roleId => new UserRole(companyId, userId, roleId)));
            rolesChanged = added.Count > 0 || removed.Count > 0;
        }

        await _accounts.ThrowIfTakenAsync(user, cancellationToken);
        // The user row is written even when only roles changed, so its version moves with every edit.
        _db.Entry(user).Property(u => u.FullName).IsModified = true;
        var emailChanged = user.Email != oldEmail;
        var now = _clock.UtcNow;
        try
        {
            await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);
            await _db.SaveChangesAsync(cancellationToken);
            if (rolesChanged)
            {
                await _permissions.BumpVersionAsync([companyId], cancellationToken);
            }

            if (emailChanged)
            {
                // Links sent to the old address stop working.
                await _db.PasswordResetTokens.Where(t => t.UserId == userId && t.UsedAt == null)
                    .ExecuteUpdateAsync(s => s.SetProperty(t => t.UsedAt, now), cancellationToken);
            }

            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (ex is not DbUpdateConcurrencyException)
        {
            // The unique indexes are the real guard against an identifier taken meanwhile.
            await _accounts.ThrowIfTakenAsync(user, cancellationToken);
            throw;
        }

        if (emailChanged && user.Status == UserStatus.Invited)
        {
            await _passwords.SendInviteAsync(userId, cancellationToken);
        }

        return await GetAsync(userId, cancellationToken);
    }

    /// <summary>Sign-in is refused from now on and every session ends (AC REQ-001 #3).</summary>
    public async Task<StaffDto> DeactivateAsync(Guid userId, long version, CancellationToken cancellationToken)
    {
        var user = await FindManageableAsync(userId, version, cancellationToken);
        await using (var transaction = await _db.Database.BeginTransactionAsync(cancellationToken))
        {
            user.Deactivate();
            await _db.SaveChangesAsync(cancellationToken);
            await _revoker.RevokeAsync(s => s.UserId == userId, UserSession.ReasonUserInactive, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        // Again after the commit: a request during the transaction may have cached the old session state.
        await _revoker.EvictAsync(s => s.UserId == userId, cancellationToken);
        return await GetAsync(userId, cancellationToken);
    }

    /// <summary>A deactivated user becomes active again, or invited (with a new link) when no password was ever set.</summary>
    public async Task<StaffDto> ActivateAsync(Guid userId, long version, CancellationToken cancellationToken)
    {
        var user = await FindManageableAsync(userId, version, cancellationToken);
        if (user.Status == UserStatus.Inactive)
        {
            await using (var transaction = await _db.Database.BeginTransactionAsync(cancellationToken))
            {
                await _limits.EnsureCanCreateStaffAsync(cancellationToken);
                user.Reactivate();
                await _db.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
            }

            if (user.Status == UserStatus.Invited)
            {
                await _passwords.SendInviteAsync(userId, cancellationToken);
            }
        }

        return await GetAsync(userId, cancellationToken);
    }

    private async Task<User> FindManageableAsync(Guid userId, long version, CancellationToken cancellationToken)
    {
        if (userId == _currentUser.UserId)
        {
            throw new BusinessRuleException(AccessProblemCodes.CannotManageSelf, "You cannot manage your own account here.");
        }

        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == userId && u.RoleKind == RoleKind.Staff, cancellationToken)
            ?? throw new NotFoundException();
        var target = await _permissions.GetEffectiveAsync(userId, cancellationToken);
        if (!target.Permissions.IsSubsetOf(await _permissions.GetGrantableAsync(cancellationToken)))
        {
            throw new ForbiddenException("This staff member has permissions that you do not hold.");
        }

        RowVersion.Ensure(user, version);
        return user;
    }

    /// <summary>Role ids are resolved through the tenant filter, so another company's role is "not found" (TS-001 step 6).</summary>
    private async Task<List<Guid>> ResolveRolesAsync(IReadOnlyList<Guid> roleIds, CancellationToken cancellationToken)
    {
        var wanted = roleIds.Distinct().ToList();
        var found = await _db.Roles.CountAsync(r => wanted.Contains(r.Id), cancellationToken);
        return found == wanted.Count ? wanted : throw new NotFoundException("The role was not found.");
    }

    private async Task EnsurePhotoAsync(Guid? photoFileId, Guid companyId, CancellationToken cancellationToken)
    {
        if (photoFileId is { } photo && !await _files.IsPhotoAsync(photo, companyId, cancellationToken))
        {
            throw new NotFoundException("The photo was not found.");
        }
    }

    private async Task EnsureGrantableAsync(IReadOnlyCollection<Guid> roleIds, CancellationToken cancellationToken)
    {
        // The Company Admin may assign any role: staff are limited to the Admin's permissions when they are evaluated.
        if (_currentUser.RoleKind == RoleKind.CompanyAdmin)
        {
            return;
        }

        var rows = await _db.RolePermissions.AsNoTracking().Where(p => roleIds.Contains(p.RoleId)).ToListAsync(cancellationToken);
        PermissionRules.EnsureWithin(
            new PermissionSet(rows.Select(p => new Grant(p.ModuleCode, p.Action))),
            await _permissions.GetGrantableAsync(cancellationToken));
    }

    private async Task<ILookup<Guid, RoleRefDto>> RolesOfAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken)
    {
        var rows = await (
            from link in _db.UserRoles.AsNoTracking()
            join role in _db.Roles on link.RoleId equals role.Id
            where userIds.Contains(link.UserId)
            orderby role.Name
            select new { link.UserId, role.Id, role.Name }).ToListAsync(cancellationToken);
        return rows.ToLookup(r => r.UserId, r => new RoleRefDto(r.Id, r.Name));
    }
}
