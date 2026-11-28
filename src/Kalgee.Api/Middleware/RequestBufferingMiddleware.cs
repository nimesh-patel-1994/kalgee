namespace Kalgee.Api.Middleware;

/// <summary>
/// Lets the idempotency filter read the request body again after model binding: a request that carries an
/// <c>Idempotency-Key</c> header gets a rewindable body (the binder runs before endpoint filters).
/// </summary>
public sealed class RequestBufferingMiddleware
{
    /// <summary>Largest body of a request with an idempotency key (1 MB); larger gets 413.</summary>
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
            if (request.ContentLength > MaxBodyBytes)
            {
                throw TooLarge();
            }

            request.EnableBuffering(bufferThreshold: 30 * 1024);
            if (request.ContentLength is null)
            {
                // A chunked body has no declared length: read it up to the limit before the model binder does.
                await ReadWithinLimitAsync(request.Body, context.RequestAborted);
                request.Body.Position = 0;
            }
        }

        await _next(context);
    }

    private static async Task ReadWithinLimitAsync(Stream body, CancellationToken cancellationToken)
    {
        var chunk = new byte[16 * 1024];
        long total = 0;
        int read;
        while ((read = await body.ReadAsync(chunk, cancellationToken)) > 0)
        {
            total += read;
            if (total > MaxBodyBytes)
            {
                throw TooLarge();
            }
        }
    }

    private static BadHttpRequestException TooLarge() => new("Request body too large.", StatusCodes.Status413PayloadTooLarge);
}
