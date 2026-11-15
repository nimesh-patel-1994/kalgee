namespace Kalgee.Application.Common.Idempotency;

public enum IdempotencyOutcome
{
    /// <summary>The key is new; the caller runs the request and must complete or release the key.</summary>
    Started,

    /// <summary>The same request was completed before; replay the stored status and body.</summary>
    Replay,

    /// <summary>The same key is still running (409 <c>idempotency-in-progress</c>).</summary>
    InProgress,

    /// <summary>The key was used with a different request (422 <c>idempotency-key-reused</c>).</summary>
    Mismatch,
}

public sealed record IdempotencyDecision(IdempotencyOutcome Outcome, Guid RecordId, int? ResponseStatus, string? ResponseBody);

/// <summary>Stores <c>Idempotency-Key</c> records, scoped per user (SD-107, TS-001).</summary>
public interface IIdempotencyStore
{
    Task<IdempotencyDecision> BeginAsync(Guid userId, Guid? companyId, Guid key, string method, string route, byte[] requestHash, CancellationToken cancellationToken);

    Task CompleteAsync(Guid recordId, int responseStatus, string? responseBody, CancellationToken cancellationToken);

    /// <summary>Removes an unfinished record (the request failed) so the client can retry with the same key.</summary>
    Task ReleaseAsync(Guid recordId, CancellationToken cancellationToken);
}
