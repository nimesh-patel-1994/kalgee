using Kalgee.Application.Common.Errors;

namespace Kalgee.Api.Middleware;

/// <summary>
/// Lets the idempotency filter read the request body again after model binding: a request that carries an
/// <c>Idempotency-Key</c> header gets a rewindable body (the binder runs before endpoint filters).
/// </summary>
public sealed class RequestBufferingMiddleware
{
    /// <summary>Largest body of a request with an idempotency key (1 MB), unless the endpoint sets its own; larger gets 413.</summary>
    public const long MaxBodyBytes = 1024 * 1024;

    private readonly RequestDelegate _next;

    public RequestBufferingMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var request = context.Request;
        if (request.Headers.ContainsKey(Filters.IdempotencyFilter.HeaderName))
        {
            var endpoint = context.GetEndpoint()?.Metadata.GetMetadata<BufferedBodyLimit>();
            var limit = endpoint?.MaxBodyBytes ?? MaxBodyBytes;
            if (request.ContentLength > limit)
            {
                throw TooLarge(endpoint);
            }

            request.EnableBuffering(bufferThreshold: 30 * 1024);
            if (request.ContentLength is null)
            {
                // A chunked body has no declared length: read it up to the limit before the model binder does.
                await ReadWithinLimitAsync(request.Body, limit, endpoint, context.RequestAborted);
                request.Body.Position = 0;
            }
        }

        await _next(context);
    }

    private static async Task ReadWithinLimitAsync(Stream body, long limit, BufferedBodyLimit? endpoint, CancellationToken cancellationToken)
    {
        var chunk = new byte[16 * 1024];
        long total = 0;
        int read;
        while ((read = await body.ReadAsync(chunk, cancellationToken)) > 0)
        {
            total += read;
            if (total > limit)
            {
                throw TooLarge(endpoint);
            }
        }
    }

#pragma warning disable CA1859 // one of two exception types
    private static Exception TooLarge(BufferedBodyLimit? endpoint) => endpoint is null
        ? new BadHttpRequestException("Request body too large.", StatusCodes.Status413PayloadTooLarge)
        : new PayloadTooLargeException(endpoint.MaxFileBytes);
#pragma warning restore CA1859
}

/// <summary>An endpoint that takes larger bodies than 1 MB with an <c>Idempotency-Key</c>; the 413 names <see cref="MaxFileBytes"/>.</summary>
public sealed record BufferedBodyLimit(long MaxBodyBytes, long MaxFileBytes);
