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

/// <param name="Lease">
/// On <see cref="IdempotencyOutcome.Started"/>: the <c>created_at</c> this request wrote (at start or takeover). Complete and release
/// only act while the record still holds it, so a request whose key was taken over can no longer finish it (SEC-BE-019).
/// </param>
public sealed record IdempotencyDecision(IdempotencyOutcome Outcome, Guid RecordId, int? ResponseStatus, string? ResponseBody, DateTimeOffset Lease = default);

/// <summary>Stores <c>Idempotency-Key</c> records, scoped per user (SD-107, TS-001).</summary>
public interface IIdempotencyStore
{
    public static readonly TimeSpan TakeoverAfter = TimeSpan.FromSeconds(60);

    /// <param name="allowTakeover">
    /// A posting route that completes its key in its own transaction: an unfinished record of the same request older than
    /// <see cref="TakeoverAfter"/> is taken over with a new lease; the request that held the old lease can then no longer complete it
    /// (TS-017 MS-1.4 step 8).
    /// </param>
    Task<IdempotencyDecision> BeginAsync(Guid userId, Guid? companyId, Guid key, string method, string route, byte[] requestHash, bool allowTakeover, CancellationToken cancellationToken);

    /// <returns>False when the record no longer holds the lease (taken over, or already finished): nothing was stored.</returns>
    Task<bool> CompleteAsync(Guid recordId, DateTimeOffset lease, int responseStatus, string? responseBody, CancellationToken cancellationToken);

    /// <summary>Removes an unfinished record that still holds the lease (the request failed) so the client can retry with the same key.</summary>
    Task ReleaseAsync(Guid recordId, DateTimeOffset lease, CancellationToken cancellationToken);
}
