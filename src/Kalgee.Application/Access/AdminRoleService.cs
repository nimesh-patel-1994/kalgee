using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Application.Common.Paging;
using Kalgee.Domain.Access;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Access;

/// <summary>Company Admin roles maintained by the Super Admin (level 1, TS-003 step 2).</summary>
[AllowCrossTenantQuery("Platform service for the Super Admin: counts and finds the Company Admins of all companies.")]
public sealed class AdminRoleService
{
    private readonly IAppDbContext _db;
    private readonly PermissionService _permissions;

    public AdminRoleService(IAppDbContext db, PermissionService permissions)
    {
        _db = db;
        _permissions = permissions;
    }

    public async Task<PageResult<RoleSummaryDto>> ListAsync(int? page, int? pageSize, CancellationToken cancellationToken)
    {
        var request = PageRequest.Create(page, pageSize);
        var total = await _db.AdminRoles.LongCountAsync(cancellationToken);
        var items = await _db.AdminRoles.AsNoTracking()
            .OrderBy(r => r.Name).ThenBy(r => r.Id)
            .Skip(request.Skip).Take(request.PageSize)
            .Select(r => new RoleSummaryDto(r.Id, r.Name, _db.Users.IgnoreQueryFilters().Count(u => u.AdminRoleId == r.Id)) { IsSystem = r.IsSystem, Description = r.Description })
            .ToListAsync(cancellationToken);
        return PageResult<RoleSummaryDto>.From(items, request, total);
    }

    public async Task<RoleDto> GetAsync(Guid roleId, CancellationToken cancellationToken)
    {
        var role = await _db.AdminRoles.AsNoTracking().FirstOrDefaultAsync(r => r.Id == roleId, cancellationToken) ?? throw new NotFoundException();
        var permissions = await _db.AdminRolePermissions.AsNoTracking().Where(p => p.AdminRoleId == roleId).ToListAsync(cancellationToken);
        var users = await _db.Users.IgnoreQueryFilters().CountAsync(u => u.AdminRoleId == roleId, cancellationToken);
        var set = new PermissionSet(permissions.Select(p => new Grant(p.ModuleCode, p.Action)));
        return new RoleDto(role.Id, role.Name, users, PermissionRules.ToDto(set), role.Version)
        {
            IsSystem = role.IsSystem,
            Description = role.Description,
            CreatedAt = role.CreatedAt,
            UpdatedAt = role.UpdatedAt,
        };
    }

    public async Task<RoleDto> CreateAsync(RoleWriteRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var requested = PermissionRules.Parse(request.Permissions);
        var role = new AdminRole(request.Name.Trim());
        role.Describe(request.Description);
        await ThrowIfNameTakenAsync(role.Name, role.Id, cancellationToken);

        _db.AdminRoles.Add(role);
        _db.AdminRolePermissions.AddRange(requested.Grants.Select(g => new AdminRolePermission(role.Id, g.Module, g.Action)));
        await SaveAsync(role, () => _db.SaveChangesAsync(cancellationToken), cancellationToken);
        return await GetAsync(role.Id, cancellationToken);
    }

    public async Task<RoleDto> UpdateAsync(Guid roleId, RoleUpdateRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var role = await FindChangeableAsync(roleId, cancellationToken);
        RowVersion.Ensure(role, request.Version);
        var requested = PermissionRules.Parse(request.Permissions);
        var name = request.Name.Trim();
        await ThrowIfNameTakenAsync(name, role.Id, cancellationToken);

        var current = await _db.AdminRolePermissions.Where(p => p.AdminRoleId == roleId).ToListAsync(cancellationToken);
        var existing = new PermissionSet(current.Select(p => new Grant(p.ModuleCode, p.Action)));
        _db.AdminRolePermissions.RemoveRange(current.Where(p => !requested.Contains(p.ModuleCode, p.Action)));
        _db.AdminRolePermissions.AddRange(requested.Except(existing).Grants.Select(g => new AdminRolePermission(role.Id, g.Module, g.Action)));
        role.Rename(name);
        role.Describe(request.Description);
        _db.Entry(role).Property(r => r.Name).IsModified = true;

        await SaveAsync(
            role,
            async () =>
            {
                await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);
                await _db.SaveChangesAsync(cancellationToken);
                var companies = await _db.Users.IgnoreQueryFilters()
                    .Where(u => u.AdminRoleId == roleId && u.CompanyId != null)
                    .Select(u => u.CompanyId!.Value)
                    .ToListAsync(cancellationToken);
                await _permissions.BumpVersionAsync(companies, cancellationToken);
                await transaction.CommitAsync(cancellationToken);
            },
            cancellationToken);
        return await GetAsync(role.Id, cancellationToken);
    }

    public async Task DeleteAsync(Guid roleId, CancellationToken cancellationToken)
    {
        var role = await FindChangeableAsync(roleId, cancellationToken);
        await ThrowIfInUseAsync(roleId, cancellationToken);
        _db.AdminRolePermissions.RemoveRange(await _db.AdminRolePermissions.Where(p => p.AdminRoleId == roleId).ToListAsync(cancellationToken));
        _db.AdminRoles.Remove(role);
        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (ex is not DbUpdateConcurrencyException)
        {
            await ThrowIfInUseAsync(roleId, cancellationToken);
            throw;
        }
    }

    private async Task<AdminRole> FindChangeableAsync(Guid roleId, CancellationToken cancellationToken)
    {
        var role = await _db.AdminRoles.FirstOrDefaultAsync(r => r.Id == roleId, cancellationToken) ?? throw new NotFoundException();
        return role.IsSystem
            ? throw new ConflictException(AccessProblemCodes.AdminRoleSystem, "The system role cannot be changed or deleted.")
            : role;
    }

    private async Task ThrowIfInUseAsync(Guid roleId, CancellationToken cancellationToken)
    {
        if (await _db.Users.IgnoreQueryFilters().AnyAsync(u => u.AdminRoleId == roleId, cancellationToken))
        {
            throw new ConflictException(AccessProblemCodes.RoleInUse, "This role is assigned to a Company Admin.");
        }
    }

    private async Task SaveAsync(AdminRole role, Func<Task> save, CancellationToken cancellationToken)
    {
        try
        {
            await save();
        }
        catch (DbUpdateException ex) when (ex is not DbUpdateConcurrencyException)
        {
            await ThrowIfNameTakenAsync(role.Name, role.Id, cancellationToken);
            throw;
        }
    }

    private async Task ThrowIfNameTakenAsync(string name, Guid roleId, CancellationToken cancellationToken)
    {
#pragma warning disable CA1304, CA1311, CA1862 // translated to SQL lower()
        var lower = name.ToLower();
        if (await _db.AdminRoles.AnyAsync(r => r.Id != roleId && r.Name.ToLower() == lower, cancellationToken))
#pragma warning restore CA1304, CA1311, CA1862
        {
            throw new ConflictException(AccessProblemCodes.RoleNameTaken, "A role with this name already exists.");
        }
    }
}
