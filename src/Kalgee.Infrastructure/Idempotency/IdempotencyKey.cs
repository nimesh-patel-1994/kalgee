namespace Kalgee.Infrastructure.Idempotency;

/// <summary>Row of <c>idempotency_keys</c> (TS-001): one record per user and client key.</summary>
public sealed class IdempotencyKey
{
    public const string InProgress = "in_progress";
    public const string Completed = "completed";

    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid UserId { get; set; }

    public Guid Key { get; set; }

    public Guid? CompanyId { get; set; }

    public string Method { get; set; } = string.Empty;

    public string Route { get; set; } = string.Empty;

#pragma warning disable CA1819 // hash bytes are stored as bytea
    public byte[] RequestHash { get; set; } = [];
#pragma warning restore CA1819

    public string Status { get; set; } = InProgress;

    public int? ResponseStatus { get; set; }

    public string? ResponseBody { get; set; }

    public Guid? ResourceId { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset ExpiresAt { get; set; }
}
