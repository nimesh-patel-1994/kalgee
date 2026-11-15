namespace Kalgee.Domain.Common;

/// <summary>Entity with audit columns; the audit interceptor is the only writer of these values.</summary>
public abstract class AuditedEntity : Entity, IAudited
{
    public DateTimeOffset CreatedAt { get; private set; }

    public Guid? CreatedBy { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public Guid? UpdatedBy { get; private set; }

    /// <summary>Called by the persistence layer only.</summary>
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
