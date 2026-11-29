namespace Kalgee.Domain.Access;

/// <summary>An immutable set of grants with the operations of the two-level rule: union of roles, ceiling intersection (TS-003).</summary>
public sealed class PermissionSet
{
    private readonly HashSet<Grant> _grants;

    public PermissionSet(IEnumerable<Grant> grants)
    {
        _grants = [.. grants];
    }

    public static PermissionSet Empty { get; } = new([]);

    /// <summary>The grants ordered by module and action.</summary>
    public IReadOnlyList<Grant> Grants => [.. _grants.OrderBy(g => g.Module, StringComparer.Ordinal).ThenBy(g => g.Action)];

    public bool Contains(string module, PermissionAction action) => _grants.Contains(new Grant(module, action));

    public PermissionSet Union(PermissionSet other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return new(_grants.Union(other._grants));
    }

    public PermissionSet Intersect(PermissionSet other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return new(_grants.Intersect(other._grants));
    }

    /// <summary>The grants of this set that <paramref name="other"/> does not have.</summary>
    public PermissionSet Except(PermissionSet other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return new(_grants.Except(other._grants));
    }

    public bool IsSubsetOf(PermissionSet other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return _grants.IsSubsetOf(other._grants);
    }
}
