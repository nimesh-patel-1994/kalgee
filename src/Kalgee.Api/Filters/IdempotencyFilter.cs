using System.Security.Cryptography;
using System.Text.Json;

using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Application.Common.Idempotency;

using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.Options;

namespace Kalgee.Api.Filters;

/// <summary>
/// Create endpoints accept an <c>Idempotency-Key</c> header (UUID, per user); payments require it. Same key and request: the first result is
/// replayed; different request: 422 <c>idempotency-key-reused</c>; first still running: 409 <c>idempotency-in-progress</c>.
/// Only 2xx results are kept; a failed request releases its key so the client can retry (SD-107, TS-001). A handler that
/// returns a plain object (not an <c>IResult</c>) counts as 200; an <c>IResult</c> without a status code fails loudly.
/// shortcut(BE-005): anonymous requests (no user) skip idempotency and the replay does not repeat the Location header; upgrade
/// when a client needs either.
/// </summary>
public sealed class IdempotencyFilter : IEndpointFilter
{
    public const string HeaderName = "Idempotency-Key";

    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(next);

        var http = context.HttpContext;
        var services = http.RequestServices;
        var user = services.GetRequiredService<ICurrentUser>();
        if (!http.Request.Headers.TryGetValue(HeaderName, out var header) || user.UserId is not { } userId)
        {
            return user.UserId is not null && http.GetEndpoint()?.Metadata.GetMetadata<IdempotencyKeyAccepted>() is { Required: true }
                ? throw new ValidationFailedException(HeaderName, "Idempotency-Key is required.")
                : await next(context);
        }

        if (!Guid.TryParse(header.ToString(), out var key))
        {
            throw new ValidationFailedException(HeaderName, "Idempotency-Key must be a UUID.");
        }

        var store = services.GetRequiredService<IIdempotencyStore>();
        var decision = await store.BeginAsync(
            userId,
            services.GetRequiredService<ITenantContext>().CompanyId,
            key,
            http.Request.Method,
            http.Request.Path.Value + http.Request.QueryString.Value,
            await HashRequestAsync(http.Request, http.RequestAborted),
            http.RequestAborted);

        switch (decision.Outcome)
        {
            case IdempotencyOutcome.Replay:
                return decision.ResponseBody is null
                    ? Results.StatusCode(decision.ResponseStatus ?? StatusCodes.Status200OK)
                    : Results.Text(decision.ResponseBody, "application/json", statusCode: decision.ResponseStatus);
            case IdempotencyOutcome.InProgress:
                throw new ConflictException(Errors.ProblemCodes.IdempotencyInProgress, "A request with this Idempotency-Key is still running.");
            case IdempotencyOutcome.Mismatch:
                throw new BusinessRuleException(Errors.ProblemCodes.IdempotencyKeyReused, "This Idempotency-Key was already used for a different request.");
        }

        object? result;
        try
        {
            result = await next(context);
        }
        catch
        {
            await store.ReleaseAsync(decision.RecordId, CancellationToken.None);
            throw;
        }

        if (result is IResult and not IStatusCodeHttpResult)
        {
            await store.ReleaseAsync(decision.RecordId, CancellationToken.None);
            throw new InvalidOperationException("An endpoint with WithIdempotency must return a result that has a status code.");
        }

        var statusCode = result is IStatusCodeHttpResult status ? status.StatusCode ?? StatusCodes.Status200OK : StatusCodes.Status200OK;
        if (statusCode is >= 200 and < 300)
        {
            string? body = null;
            var payload = result is IValueHttpResult valueResult ? valueResult.Value : result;
            if (payload is not null)
            {
                var json = services.GetRequiredService<IOptions<Microsoft.AspNetCore.Http.Json.JsonOptions>>().Value.SerializerOptions;
                body = JsonSerializer.Serialize(payload, payload.GetType(), json);
            }

            await store.CompleteAsync(decision.RecordId, statusCode, body, CancellationToken.None);
        }
        else
        {
            await store.ReleaseAsync(decision.RecordId, CancellationToken.None);
        }

        return result;
    }

    private static async Task<byte[]> HashRequestAsync(HttpRequest request, CancellationToken cancellationToken)
    {
        // The body was buffered by RequestBufferingMiddleware, so it can be rewound after model binding.
        request.Body.Position = 0;
        var hash = await SHA256.HashDataAsync(request.Body, cancellationToken);
        request.Body.Position = 0;
        return hash;
    }
}

public static class IdempotencyFilterExtensions
{
    /// <summary>Adds <c>Idempotency-Key</c> support to a create endpoint (add it after <c>WithValidation</c>).</summary>
    /// <param name="builder">The endpoint.</param>
    /// <param name="required">A request without the header is a 400.</param>
    public static RouteHandlerBuilder WithIdempotency(this RouteHandlerBuilder builder, bool required = false)
    {
        ArgumentNullException.ThrowIfNull(builder);
        return builder.WithMetadata(new IdempotencyKeyAccepted(required)).AddEndpointFilter<RouteHandlerBuilder, IdempotencyFilter>();
    }
}

/// <summary>Endpoint metadata of a create that accepts <c>Idempotency-Key</c>; the mobile-readiness check reads it (TS-007).</summary>
public sealed record IdempotencyKeyAccepted(bool Required = false);
