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

    public Task InvokeAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (context.Request.Headers.ContainsKey(Filters.IdempotencyFilter.HeaderName))
        {
            if (context.Request.ContentLength > MaxBodyBytes)
            {
                throw new BadHttpRequestException("Request body too large.", StatusCodes.Status413PayloadTooLarge);
            }

            context.Request.EnableBuffering(bufferThreshold: 30 * 1024, bufferLimit: MaxBodyBytes);
        }

        return _next(context);
    }
}
