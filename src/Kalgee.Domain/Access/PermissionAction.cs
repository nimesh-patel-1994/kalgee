namespace Kalgee.Domain.Access;

/// <summary>What can be done in a module (REQ-001); the order is the order of the contract enum <c>Action</c>.</summary>
public enum PermissionAction
{
    View,
    Create,
    Edit,
    Delete,
    Export,
}
