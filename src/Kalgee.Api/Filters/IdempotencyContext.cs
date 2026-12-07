using System.Text.Json;

using Kalgee.Api.Errors;
using Kalgee.Application.Common.Errors;
using Kalgee.Application.Common.Idempotency;

using Microsoft.Extensions.Options;

namespace Kalgee.Api.Filters;

/// <summary>
/// The key the <see cref="IdempotencyFilter"/> started for this request, completed by a posting service inside its transaction
/// (TS-017 MS-1.4 step 8). The body is written as the filter would write it, so a replay is the same answer. Completing needs the
/// lease the key was started or taken over with (SEC-BE-019).
/// </summary>
public sealed class IdempotencyContext : IIdempotencyContext
{
    private readonly IIdempotencyStore _store;
    private readonly JsonSerializerOptions _json;
    private Guid? _recordId;
    private DateTimeOffset _lease;
    private string? _traceId;

    public IdempotencyContext(IIdempotencyStore store, IOptions<Microsoft.AspNetCore.Http.Json.JsonOptions> json)
    {
        ArgumentNullException.ThrowIfNull(json);
        _store = store;
        _json = json.Value.SerializerOptions;
    }

    /// <summary>The service stored the response; the filter leaves the record alone.</summary>
    internal bool Completed { get; private set; }

    /// <summary>Set by the filter when it starts a key on a route that completes in its transaction.</summary>
    internal void Start(Guid recordId, DateTimeOffset lease, string traceId)
    {
        _recordId = recordId;
        _lease = lease;
        _traceId = traceId;
    }

    public Task CompleteInTransactionAsync(int status, object? body, CancellationToken cancellationToken) =>
        StoreAsync(status, body is null ? null : JsonSerializer.Serialize(body, body.GetType(), _json), cancellationToken);

    public Task CompleteWithProblemInTransactionAsync(Exception refusal, CancellationToken cancellationToken)
    {
        var problem = ProblemDetailsExceptionHandler.ToProblem(refusal, _traceId ?? string.Empty);
        return StoreAsync(problem.Status ?? 500, JsonSerializer.Serialize(problem, _json), cancellationToken);
    }

    private async Task StoreAsync(int status, string? body, CancellationToken cancellationToken)
    {
        if (_recordId is not { } recordId)
        {
            return;
        }

        if (!await _store.CompleteAsync(recordId, _lease, status, body, cancellationToken))
        {
            // A retry took the key over while this request was stalled: it owns the posting now.
            throw new ConflictException(Errors.ProblemCodes.IdempotencyInProgress, "A retry with this Idempotency-Key took the request over.");
        }

        Completed = true;
    }
}
