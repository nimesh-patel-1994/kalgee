using System.Linq.Expressions;

using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Application.Common.Paging;
using Kalgee.Domain.Access;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Access;

/// <summary>Staff roles of the company (level 2), the module catalogue and the caller's own permissions (TS-003).</summary>
public sealed class RoleService
{
    private static readonly Dictionary<string, Expression<Func<Role, object?>>> SortFields = new()
    {
        ["name"] = r => r.Name,
        ["createdAt"] = r => r.CreatedAt,
    };

    private readonly IAppDbContext _db;
    private readonly ITenantContext _tenant;
    private readonly ICurrentUser _currentUser;
    private readonly PermissionService _permissions;

    public RoleService(IAppDbContext db, ITenantContext tenant, ICurrentUser currentUser, PermissionService permissions)
    {
        _db = db;
        _tenant = tenant;
        _currentUser = currentUser;
        _permissions = permissions;
    }

    public async Task<PageResult<ModuleDto>> ListModulesAsync(int? page, int? pageSize, CancellationToken cancellationToken)
    {
        var request = PageRequest.Create(page, pageSize);
        var total = await _db.Modules.LongCountAsync(cancellationToken);
        var rows = await _db.Modules.AsNoTracking().OrderBy(m => m.SortOrder).Skip(request.Skip).Take(request.PageSize).ToListAsync(cancellationToken);
        var items = rows.Select(m => new ModuleDto(m.Code, m.Name, [.. m.AllowedActions.Select(a => Enum.Parse<PermissionAction>(a, ignoreCase: true))])).ToList();
        return PageResult<ModuleDto>.From(items, request, total);
    }

    public async Task<MyPermissionsDto> GetMineAsync(CancellationToken cancellationToken)
    {
        var userId = _currentUser.UserId ?? throw new ForbiddenException();
        var effective = await _permissions.GetEffectiveAsync(userId, cancellationToken);
        return new MyPermissionsDto(effective.RoleKind, PermissionRules.ToDto(effective.Permissions), effective.EnabledModules)
        {
            // Only a 'login as' session gives the Super Admin a company.
            Impersonating = effective.RoleKind == Domain.Users.RoleKind.SuperAdmin && _tenant.CompanyId is not null,
        };
    }

    public async Task<PageResult<RoleSummaryDto>> ListAsync(int? page, int? pageSize, string? q, string? sort, CancellationToken cancellationToken)
    {
        var request = PageRequest.Create(page, pageSize);
        var order = SortSpec<Role>.Parse(sort, SortFields, "name");
        var roles = _db.Roles.AsQueryable();
        if (SearchTerm.Parse(q) is { } term)
        {
#pragma warning disable CA1304, CA1311, CA1862 // translated to SQL lower()
            roles = roles.Where(r => r.Name.ToLower().Contains(term));
#pragma warning restore CA1304, CA1311, CA1862
        }

        return await roles.ToPageResultAsync(request, order, r => new RoleSummaryDto(r.Id, r.Name, _db.UserRoles.Count(u => u.RoleId == r.Id)) { Description = r.Description }, cancellationToken);
    }

    public async Task<RoleDto> GetAsync(Guid roleId, CancellationToken cancellationToken)
    {
        var role = await _db.Roles.AsNoTracking().FirstOrDefaultAsync(r => r.Id == roleId, cancellationToken) ?? throw new NotFoundException();
        var permissions = await _db.RolePermissions.AsNoTracking().Where(p => p.RoleId == roleId).ToListAsync(cancellationToken);
        var users = await _db.UserRoles.CountAsync(u => u.RoleId == roleId, cancellationToken);
        var set = new PermissionSet(permissions.Select(p => new Grant(p.ModuleCode, p.Action)));
        return new RoleDto(role.Id, role.Name, users, PermissionRules.ToDto(set), role.Version)
        {
            Description = role.Description,
            CreatedAt = role.CreatedAt,
            UpdatedAt = role.UpdatedAt,
        };
    }

    public async Task<RoleDto> CreateAsync(RoleWriteRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var companyId = _tenant.CompanyId ?? throw new ForbiddenException();
        var requested = PermissionRules.Parse(request.Permissions);
        PermissionRules.EnsureWithin(requested, await _permissions.GetGrantableAsync(cancellationToken));
        var role = new Role(request.Name.Trim());
        role.Describe(request.Description);
        await ThrowIfNameTakenAsync(role.Name, role.Id, cancellationToken);

        _db.Roles.Add(role);
        _db.RolePermissions.AddRange(requested.Grants.Select(g => new RolePermission(companyId, role.Id, g.Module, g.Action)));
        await SaveAsync(role, () => _db.SaveChangesAsync(cancellationToken), cancellationToken);
        return await GetAsync(role.Id, cancellationToken);
    }

    public async Task<RoleDto> UpdateAsync(Guid roleId, RoleUpdateRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var companyId = _tenant.CompanyId ?? throw new ForbiddenException();
        var role = await _db.Roles.FirstOrDefaultAsync(r => r.Id == roleId, cancellationToken) ?? throw new NotFoundException();
        RowVersion.Ensure(role, request.Version);
        var requested = PermissionRules.Parse(request.Permissions);
        PermissionRules.EnsureWithin(requested, await _permissions.GetGrantableAsync(cancellationToken));
        var name = request.Name.Trim();
        await ThrowIfNameTakenAsync(name, role.Id, cancellationToken);

        var current = await _db.RolePermissions.Where(p => p.RoleId == roleId).ToListAsync(cancellationToken);
        var existing = new PermissionSet(current.Select(p => new Grant(p.ModuleCode, p.Action)));
        _db.RolePermissions.RemoveRange(current.Where(p => !requested.Contains(p.ModuleCode, p.Action)));
        _db.RolePermissions.AddRange(requested.Except(existing).Grants.Select(g => new RolePermission(companyId, role.Id, g.Module, g.Action)));
        role.Rename(name);
        role.Describe(request.Description);
        // The role row is written even when only permissions changed, so its version moves with every edit.
        _db.Entry(role).Property(r => r.Name).IsModified = true;

        await SaveAsync(
            role,
            async () =>
            {
                await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);
                await _db.SaveChangesAsync(cancellationToken);
                await _permissions.BumpVersionAsync([companyId], cancellationToken);
                await transaction.CommitAsync(cancellationToken);
            },
            cancellationToken);
        return await GetAsync(role.Id, cancellationToken);
    }

    public async Task DeleteAsync(Guid roleId, CancellationToken cancellationToken)
    {
        var role = await _db.Roles.FirstOrDefaultAsync(r => r.Id == roleId, cancellationToken) ?? throw new NotFoundException();
        await ThrowIfInUseAsync(roleId, cancellationToken);
        // Loaded so the audit entry lists the permissions the role had.
        _db.RolePermissions.RemoveRange(await _db.RolePermissions.Where(p => p.RoleId == roleId).ToListAsync(cancellationToken));
        _db.Roles.Remove(role);
        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (ex is not DbUpdateConcurrencyException)
        {
            // The foreign key of user_roles is the real guard against an assignment made meanwhile.
            await ThrowIfInUseAsync(roleId, cancellationToken);
            throw;
        }
    }

    private async Task ThrowIfInUseAsync(Guid roleId, CancellationToken cancellationToken)
    {
        if (await _db.UserRoles.AnyAsync(u => u.RoleId == roleId, cancellationToken))
        {
            throw new ConflictException(AccessProblemCodes.RoleInUse, "This role is assigned to staff. Remove it from them first.");
        }
    }

    private async Task SaveAsync(Role role, Func<Task> save, CancellationToken cancellationToken)
    {
        try
        {
            await save();
        }
        catch (DbUpdateException ex) when (ex is not DbUpdateConcurrencyException)
        {
            // The unique index is the real guard against a name taken meanwhile.
            await ThrowIfNameTakenAsync(role.Name, role.Id, cancellationToken);
            throw;
        }
    }

    private async Task ThrowIfNameTakenAsync(string name, Guid roleId, CancellationToken cancellationToken)
    {
#pragma warning disable CA1304, CA1311, CA1862 // translated to SQL lower()
        var lower = name.ToLower();
        if (await _db.Roles.AnyAsync(r => r.Id != roleId && r.Name.ToLower() == lower, cancellationToken))
#pragma warning restore CA1304, CA1311, CA1862
        {
            throw new ConflictException(AccessProblemCodes.RoleNameTaken, "A role with this name already exists.");
        }
    }
}
