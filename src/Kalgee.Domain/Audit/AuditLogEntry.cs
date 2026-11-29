using System.Net;

namespace Kalgee.Domain.Audit;

public enum AuditActorKind
{
    SuperAdmin,
    CompanyAdmin,
    Staff,
    System,
    Anonymous,
}

/// <summary>One line of the append-only audit trail (TS-004). A company id of null marks a platform entry.</summary>
public sealed class AuditLogEntry
{
    public Guid Id { get; private set; } = Guid.CreateVersion7();

    public Guid? CompanyId { get; init; }

    public required DateTimeOffset OccurredAt { get; init; }

    public Guid? ActorUserId { get; init; }

    public required AuditActorKind ActorRoleKind { get; init; }

    public bool ViaImpersonation { get; init; }

    public required string EntityType { get; init; }

    public Guid? EntityId { get; init; }

    public required string Action { get; init; }

    /// <summary>JSON object <c>{ field: { old, new } }</c>, sensitive values already masked.</summary>
    public string? Changes { get; init; }

    public IPAddress? Ip { get; init; }

    public string? TraceId { get; init; }
}
