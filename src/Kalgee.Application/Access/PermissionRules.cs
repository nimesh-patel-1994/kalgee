using Kalgee.Application.Common.Errors;
using Kalgee.Domain.Access;

namespace Kalgee.Application.Access;

/// <summary>Checks and converts the permission lists of both role levels.</summary>
public static class PermissionRules
{
    public const int MaxEntries = 200;

    /// <summary>An unknown module, or an action the module does not support, is a 400 (TS-003).</summary>
    public static PermissionSet Parse(IReadOnlyList<ModulePermissionDto> permissions)
    {
        ArgumentNullException.ThrowIfNull(permissions);
        var errors = new List<string>();
        var grants = new List<Grant>();
        foreach (var entry in permissions)
        {
            if (ModuleCatalogue.All.All(m => m.Code != entry.Module))
            {
                errors.Add($"Unknown module '{entry.Module}'.");
                continue;
            }

            foreach (var grant in entry.Actions.Select(a => new Grant(entry.Module, a)))
            {
                if (ModuleCatalogue.Everything.Contains(grant.Module, grant.Action))
                {
                    grants.Add(grant);
                }
                else
                {
                    errors.Add($"'{grant}' is not an action of that module.");
                }
            }
        }

        return errors.Count == 0
            ? new PermissionSet(grants)
            : throw new ValidationFailedException(new Dictionary<string, string[]> { ["permissions"] = [.. errors.Distinct()] });
    }

    public static IReadOnlyList<ModulePermissionDto> ToDto(PermissionSet permissions)
    {
        ArgumentNullException.ThrowIfNull(permissions);
        return [.. permissions.Grants.GroupBy(g => g.Module).Select(g => new ModulePermissionDto(g.Key, [.. g.Select(x => x.Action)]))];
    }

    /// <summary>The grant ceiling (SEC-BE-006): everything in <paramref name="requested"/> must be in <paramref name="grantable"/>.</summary>
    public static void EnsureWithin(PermissionSet requested, PermissionSet grantable)
    {
        ArgumentNullException.ThrowIfNull(requested);
        var refused = requested.Except(grantable).Grants;
        if (refused.Count > 0)
        {
            var names = refused.Select(g => g.ToString()).ToArray();
            throw new BusinessRuleException(
                AccessProblemCodes.PermissionNotGrantable,
                "You cannot grant these permissions: " + string.Join(", ", names) + ".",
                new Dictionary<string, string[]> { ["permissions"] = names })
            {
                Extensions = new Dictionary<string, object>
                {
                    ["refused"] = refused.Select(g => new { module = g.Module, action = Grant.ActionName(g.Action) }).ToArray(),
                },
            };
        }
    }
}

public static class AccessProblemCodes
{
    public const string PermissionNotGrantable = "permission-not-grantable";
    public const string RoleNameTaken = "role-name-taken";
    public const string RoleInUse = "role-in-use";
    public const string AdminRoleSystem = "system-role";
    public const string CannotManageSelf = "cannot-manage-self";
}
