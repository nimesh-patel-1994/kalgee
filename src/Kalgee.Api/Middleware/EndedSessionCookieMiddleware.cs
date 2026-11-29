using System.Data.Common;

using Kalgee.Api.Endpoints;
using Kalgee.Application.Auth;

namespace Kalgee.Api.Middleware;

/// <summary>
/// BUG-002: a refused refresh or logout removes the refresh cookie when the cookie's own session has ended. After the
/// inactivity sign-out the logout call is refused before it reaches its handler, so the handler cannot do this. Runs when
/// the response starts, because the exception handler clears headers set earlier.
/// </summary>
public sealed partial class EndedSessionCookieMiddleware
{
    private static readonly PathString Refresh = new(V1RouteGroup.Prefix + "/auth/refresh");
    private static readonly PathString Logout = new(V1RouteGroup.Prefix + "/auth/logout");

    private readonly RequestDelegate _next;
    private readonly ILogger<EndedSessionCookieMiddleware> _logger;

    public EndedSessionCookieMiddleware(RequestDelegate next, ILogger<EndedSessionCookieMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The ended-session cookie check failed with {FailureType}; the cookie was kept")]
    private partial void LogLookupFailed(string failureType);

    public Task InvokeAsync(HttpContext context, AuthService auth)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(auth);

        var path = context.Request.Path;
        if ((path.StartsWithSegments(Refresh, StringComparison.OrdinalIgnoreCase) || path.StartsWithSegments(Logout, StringComparison.OrdinalIgnoreCase))
            && context.Request.Cookies[RefreshCookie.Name] is { Length: > 0 } token)
        {
            context.Response.OnStarting(async () =>
            {
                if (context.Response.StatusCode != StatusCodes.Status401Unauthorized)
                {
                    return;
                }

                try
                {
                    if (await auth.IsEndedSessionTokenAsync(token, context.RequestAborted))
                    {
                        RefreshCookie.Expire(context.Response);
                    }
                }
                catch (Exception failure) when (failure is DbException or OperationCanceledException or InvalidOperationException)
                {
                    // Tidying up must not turn the 401 into a 500: the cookie stays and is refused again next time.
                    LogLookupFailed(failure.GetType().Name);
                }
            });
        }

        return _next(context);
    }
}
