namespace Kalgee.Api.Middleware;

/// <summary>Response headers that harden a JSON API (nothing here is renderable content).</summary>
public sealed class SecurityHeadersMiddleware
{
    private readonly RequestDelegate _next;

    public SecurityHeadersMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public Task InvokeAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        Apply(context.Response);
        return _next(context);
    }

    /// <summary>Also called by the exception handler: it clears the response headers before it writes the problem.</summary>
    public static void Apply(HttpResponse response)
    {
        ArgumentNullException.ThrowIfNull(response);
        var headers = response.Headers;
        headers["X-Content-Type-Options"] = "nosniff";
        headers["X-Frame-Options"] = "DENY";
        headers["Referrer-Policy"] = "no-referrer";
        headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";
        headers["Content-Security-Policy"] = "default-src 'none'; frame-ancestors 'none'";
        // Tokens and account data must not be cached (SEC-010).
        var path = response.HttpContext.Request.Path;
        if (path.StartsWithSegments("/v1/auth", StringComparison.OrdinalIgnoreCase) || path.StartsWithSegments("/v1/me", StringComparison.OrdinalIgnoreCase))
        {
            headers.CacheControl = "no-store";
        }

        // A shared invoice opens without sign-in: every answer, also a refusal, stays out of caches and search engines (SEC-BE-028).
        if (path.StartsWithSegments("/v1/shared", StringComparison.OrdinalIgnoreCase))
        {
            headers.CacheControl = "no-store";
            headers["X-Robots-Tag"] = "noindex";
        }
    }
}
