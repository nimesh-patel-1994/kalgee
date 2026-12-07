namespace Kalgee.Application.Common.Idempotency;

/// <summary>
/// The <c>Idempotency-Key</c> of the current request, for the posting routes that complete it in their own transaction (TS-017 MS-1.4
/// step 8, SEC-BE-019): a commit always has its stored response and a rollback leaves none. Without a key (or outside a request) the
/// calls do nothing.
/// </summary>
public interface IIdempotencyContext
{
    /// <summary>
    /// Stores the response of the key in the current transaction; the endpoint must answer with the same status and body. Throws 409
    /// <c>idempotency-in-progress</c> when a retry has taken the key over, so the caller's transaction rolls back and nothing posts twice.
    /// </summary>
    Task CompleteInTransactionAsync(int status, object? body, CancellationToken cancellationToken);

    /// <summary>
    /// Stores the problem answer of <paramref name="refusal"/> in the current transaction, for a refusal whose state is committed (a
    /// failed approval): a retry with the key gets the same answer.
    /// </summary>
    Task CompleteWithProblemInTransactionAsync(Exception refusal, CancellationToken cancellationToken);
}
