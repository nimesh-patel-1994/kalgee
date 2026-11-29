namespace Kalgee.Domain.Common;

/// <summary>Base for every persisted entity: UUID v7 id and the PostgreSQL <c>xmin</c> concurrency token (SD-103, SD-104).</summary>
public abstract class Entity
{
    public Guid Id { get; protected set; } = Guid.CreateVersion7();

    /// <summary>Row version (PostgreSQL <c>xmin</c>), mapped as a concurrency token; edits send it back as <c>version</c>.</summary>
    [NotAudited]
    public uint Version { get; protected set; }
}
