using Kalgee.Domain.Common;

namespace Kalgee.Domain.Access;

/// <summary>A staff role of one company (level 2, TS-003).</summary>
public sealed class Role : AuditedEntity, ITenantOwned
{
    public const int MaxNameLength = 80;

    public const int MaxDescriptionLength = 500;

    public Role(string name)
    {
        Name = name;
    }

    public Guid CompanyId { get; set; }

    public string Name { get; private set; }

    public string? Description { get; private set; }

    public void Rename(string name) => Name = name;

    public void Describe(string? description) => Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
}

/// <summary>One permission of a staff role. The company id is part of the key, so it is given at construction.</summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage("Naming", "CA1711", Justification = "Named after the table (tech spec 3.1).")]
public sealed class RolePermission : AuditedLink, ITenantOwned
{
    public RolePermission(Guid companyId, Guid roleId, string moduleCode, PermissionAction action)
    {
        CompanyId = companyId;
        RoleId = roleId;
        ModuleCode = moduleCode;
        Action = action;
    }

    public Guid CompanyId { get; set; }

    public Guid RoleId { get; private set; }

    public string ModuleCode { get; private set; }

    public PermissionAction Action { get; private set; }

    public override string AuditParentType => "role";

    public override Guid AuditParentId => RoleId;

    public override string AuditField => "permissions";

    public override string AuditValue => new Grant(ModuleCode, Action).ToString();
}

/// <summary>A role given to a staff member; the effective permissions are the union of the roles.</summary>
public sealed class UserRole : AuditedLink, ITenantOwned
{
    public UserRole(Guid companyId, Guid userId, Guid roleId)
    {
        CompanyId = companyId;
        UserId = userId;
        RoleId = roleId;
    }

    public Guid CompanyId { get; set; }

    public Guid UserId { get; private set; }

    public Guid RoleId { get; private set; }

    public override string AuditParentType => "user";

    public override Guid AuditParentId => UserId;

    public override string AuditField => "roleIds";

    public override string AuditValue => RoleId.ToString();
}
