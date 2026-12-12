using Kalgee.Domain.Users;

namespace Kalgee.Application.Audit;

/// <summary>
/// A security event (SEC-005). <see cref="Actor"/> is given when the user proved who they are during an anonymous request
/// (sign-in, password reset); otherwise the actor is the caller of the request.
/// </summary>
public sealed record SecurityEvent(string Name, Guid? UserId, Guid? CompanyId)
{
    /// <summary>What the audit entry is about.</summary>
    public string EntityType { get; init; } = "user";

    /// <summary>The record the entry is about, when it is not the user.</summary>
    public Guid? EntityId { get; init; }

    public Guid? SessionId { get; init; }

    public string? MaskedIdentifier { get; init; }

    public RoleKind? Actor { get; init; }

    /// <summary>What was asked for, for a refused permission: method and route pattern.</summary>
    public string? Target { get; init; }

    /// <summary>The reason the caller gave ('login as'). Stored in the audit trail only, not logged.</summary>
    public string? Reason { get; init; }
}

/// <summary>
/// Records security events in the audit trail and the log, without passwords, tokens or full identifiers (SEC-005, SEC-006).
/// Call it inside the caller's transaction where there is one. Entity changes are recorded by the audit interceptor.
/// </summary>
public interface IAuditWriter
{
    Task WriteAsync(SecurityEvent securityEvent, CancellationToken cancellationToken);
}
