using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Domain.Access;
using Kalgee.Domain.Users;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace Kalgee.Application.Access;

public sealed record EffectivePermissions(RoleKind RoleKind, PermissionSet Permissions, IReadOnlyList<string> EnabledModules);

/// <summary>
/// The effective permissions of a user (TS-003 steps 4 and 5): the Company Admin has the permissions of the assigned admin role,
/// staff have the union of their roles limited to what the Company Admin has now. Cached for 60 seconds under a key that holds the
/// company's <c>permissions_version</c>, so a change applies on the next request.
/// </summary>
[AllowCrossTenantQuery("Resolves the grants of one user, also of the Super Admin who has no company; every tenant read names the company.")]
public sealed class PermissionService
{
    private static readonly TimeSpan CacheLifetime = TimeSpan.FromSeconds(60);

    private readonly IAppDbContext _db;
    private readonly ITenantContext _tenant;
    private readonly ICurrentUser _currentUser;
    private readonly IMemoryCache _cache;

    public PermissionService(IAppDbContext db, ITenantContext tenant, ICurrentUser currentUser, IMemoryCache cache)
    {
        _db = db;
        _tenant = tenant;
        _currentUser = currentUser;
        _cache = cache;
    }

    public async Task<EffectivePermissions> GetEffectiveAsync(Guid userId, CancellationToken cancellationToken)
    {
        var user = await _db.Users.IgnoreQueryFilters().AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => new
            {
                u.RoleKind,
                u.CompanyId,
                Version = _db.Companies.Where(c => c.Id == u.CompanyId).Select(c => c.PermissionsVersion).FirstOrDefault(),
            })
            .FirstOrDefaultAsync(cancellationToken);
        if (user is null)
        {
            return new(RoleKind.Staff, PermissionSet.Empty, []);
        }

        if (user.CompanyId is not { } companyId)
        {
            // The Super Admin has the actions of a company only while working inside one (impersonation).
            return _tenant.CompanyId is null
                ? new(user.RoleKind, PermissionSet.Empty, [])
                : new(user.RoleKind, ModuleCatalogue.Everything, AllModules());
        }

        var permissions = await _cache.GetOrCreateAsync(
            ("permissions", userId, user.Version),
            entry =>
            {
                entry.AbsoluteExpirationRelativeToNow = CacheLifetime;
                return LoadAsync(userId, companyId, user.RoleKind, cancellationToken);
            });
        // All modules are enabled in MS-1.1; plans narrow this from WB-1.2.2.
        return new(user.RoleKind, permissions!, AllModules());
    }

    /// <summary>What the caller may give to others: their own permissions; a Super Admin inside a company is limited by its Admin.</summary>
    // shortcut(BE-018): during 'login as' /v1/me/permissions shows everything while granting is capped here; upgrade
    // when the role screens must show the cap (until then the Super Admin gets 'permission-not-grantable').
    public async Task<PermissionSet> GetGrantableAsync(CancellationToken cancellationToken)
    {
        var userId = _currentUser.UserId ?? throw new ForbiddenException();
        var effective = await GetEffectiveAsync(userId, cancellationToken);
        return effective.RoleKind == RoleKind.SuperAdmin
            ? await CompanyCeilingAsync(_tenant.CompanyId ?? throw new ForbiddenException(), cancellationToken)
            : effective.Permissions;
    }

    /// <summary>Marks the permissions of these companies as changed; call inside the transaction of the change.</summary>
    public async Task BumpVersionAsync(IReadOnlyCollection<Guid> companyIds, CancellationToken cancellationToken) =>
        await _db.Companies.Where(c => companyIds.Contains(c.Id))
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.PermissionsVersion, c => c.PermissionsVersion + 1), cancellationToken);

    private async Task<PermissionSet> LoadAsync(Guid userId, Guid companyId, RoleKind roleKind, CancellationToken cancellationToken)
    {
        var ceiling = await CompanyCeilingAsync(companyId, cancellationToken);
        if (roleKind == RoleKind.CompanyAdmin)
        {
            return ceiling;
        }

        var roleIds = _db.UserRoles.IgnoreQueryFilters().Where(r => r.CompanyId == companyId && r.UserId == userId).Select(r => r.RoleId);
        var granted = await _db.RolePermissions.IgnoreQueryFilters().AsNoTracking()
            .Where(p => p.CompanyId == companyId && roleIds.Contains(p.RoleId))
            .Select(p => new { p.ModuleCode, p.Action })
            .ToListAsync(cancellationToken);
        return new PermissionSet(granted.Select(p => new Grant(p.ModuleCode, p.Action))).Intersect(ceiling);
    }

    /// <summary>The permissions of the company's Admin; nothing while the company has none.</summary>
    private async Task<PermissionSet> CompanyCeilingAsync(Guid companyId, CancellationToken cancellationToken)
    {
        var adminRoleIds = _db.Users.IgnoreQueryFilters()
            .Where(u => u.CompanyId == companyId && u.RoleKind == RoleKind.CompanyAdmin)
            .Select(u => u.AdminRoleId);
        var granted = await _db.AdminRolePermissions.AsNoTracking()
            .Where(p => adminRoleIds.Contains(p.AdminRoleId))
            .Select(p => new { p.ModuleCode, p.Action })
            .ToListAsync(cancellationToken);
        return new PermissionSet(granted.Select(p => new Grant(p.ModuleCode, p.Action)));
    }

    private static IReadOnlyList<string> AllModules() => [.. ModuleCatalogue.All.OrderBy(m => m.SortOrder).Select(m => m.Code)];
}
