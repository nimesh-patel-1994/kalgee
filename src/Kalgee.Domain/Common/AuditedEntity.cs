namespace Kalgee.Domain.Common;

/// <summary>Entity with audit columns; the audit interceptor is the only writer of these values.</summary>
public abstract class AuditedEntity : Entity, IStampable
{
    [NotAudited]
    public DateTimeOffset CreatedAt { get; private set; }

    [NotAudited]
    public Guid? CreatedBy { get; private set; }

    [NotAudited]
    public DateTimeOffset UpdatedAt { get; private set; }

    [NotAudited]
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
