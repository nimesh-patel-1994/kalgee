namespace Kalgee.Domain.Common;

/// <summary>Audit columns stamped by the server, never by the client (REQ-NFR-005).</summary>
public interface IAudited
{
    DateTimeOffset CreatedAt { get; }

    Guid? CreatedBy { get; }

    DateTimeOffset UpdatedAt { get; }

    Guid? UpdatedBy { get; }
}
