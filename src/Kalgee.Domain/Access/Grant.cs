namespace Kalgee.Domain.Access;

/// <summary>One allowed action on one module, written <c>module:action</c>.</summary>
public readonly record struct Grant(string Module, PermissionAction Action)
{
    public override string ToString() => Module + ":" + ActionName(Action);

    public static string ActionName(PermissionAction action) => action switch
    {
        PermissionAction.View => "view",
        PermissionAction.Create => "create",
        PermissionAction.Edit => "edit",
        PermissionAction.Delete => "delete",
        PermissionAction.Export => "export",
        _ => throw new ArgumentOutOfRangeException(nameof(action)),
    };
}
