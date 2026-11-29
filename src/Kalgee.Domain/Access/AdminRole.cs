using Kalgee.Domain.Common;

namespace Kalgee.Domain.Access;

/// <summary>A Company Admin role defined by the Super Admin (level 1, TS-003); platform data without a company.</summary>
public sealed class AdminRole : AuditedEntity
{
    public const string FullAccessName = "Company Admin – full";

    /// <summary>The seeded system role "Company Admin – full".</summary>
    public static readonly Guid FullAccessId = Guid.Parse("01900000-0000-7000-8000-000000000001");

    public AdminRole(string name)
    {
        Name = name;
    }

    public string Name { get; private set; }

    public string? Description { get; private set; }

    /// <summary>A system role cannot be changed or deleted.</summary>
    public bool IsSystem { get; private set; }

    public void Rename(string name) => Name = name;

    public void Describe(string? description) => Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
}

[System.Diagnostics.CodeAnalysis.SuppressMessage("Naming", "CA1711", Justification = "Named after the table (tech spec 3.1).")]
public sealed class AdminRolePermission : AuditedLink
{
    public AdminRolePermission(Guid adminRoleId, string moduleCode, PermissionAction action)
    {
        AdminRoleId = adminRoleId;
        ModuleCode = moduleCode;
        Action = action;
    }

    public Guid AdminRoleId { get; private set; }

    public string ModuleCode { get; private set; }

    public PermissionAction Action { get; private set; }

    public override string AuditParentType => "adminRole";

    public override Guid AuditParentId => AdminRoleId;

    public override string AuditField => "permissions";

    public override string AuditValue => new Grant(ModuleCode, Action).ToString();
}
