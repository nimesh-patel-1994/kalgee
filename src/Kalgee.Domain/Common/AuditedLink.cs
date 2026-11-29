namespace Kalgee.Domain.Common;

/// <summary>
/// A join row that belongs to a parent record (a permission of a role, a role of a user). The audit trail records its changes
/// as one field of the parent, with the old and the new list of values (TS-004).
/// </summary>
public abstract class AuditedLink : IStampable
{
    public DateTimeOffset CreatedAt { get; private set; }

    public Guid? CreatedBy { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public Guid? UpdatedBy { get; private set; }

    /// <summary>The audit <c>entityType</c> of the parent.</summary>
    public abstract string AuditParentType { get; }

    public abstract Guid AuditParentId { get; }

    /// <summary>The field of the parent under which the values are listed.</summary>
    public abstract string AuditField { get; }

    public abstract string AuditValue { get; }

    public void Stamp(DateTimeOffset now, Guid? userId, bool isNew)
    {
        if (isNew)
        {
            CreatedAt = now;
            CreatedBy = userId;
        }

        UpdatedAt = now;
        UpdatedBy = userId;
    }
}
