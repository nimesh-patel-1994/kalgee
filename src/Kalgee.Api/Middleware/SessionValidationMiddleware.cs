using System.Security.Claims;

using Kalgee.Application.Auth;
using Kalgee.Application.Common.Errors;
using Kalgee.Infrastructure.Security;

using Microsoft.AspNetCore.Authorization;
using Microsoft.IdentityModel.JsonWebTokens;

namespace Kalgee.Api.Middleware;

/// <summary>
/// Every authenticated request is checked against its session (TS-002 step 6): unknown, revoked, expired or idle gives 401
/// <c>session-expired</c>. On an anonymous endpoint such a token is ignored, so a client can still sign in or refresh.
/// </summary>
public sealed class SessionValidationMiddleware
{
    private readonly RequestDelegate _next;

    public SessionValidationMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public async Task InvokeAsync(HttpContext context, SessionService sessions)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(sessions);

        if (context.User.Identity?.IsAuthenticated == true)
        {
            var anonymous = context.GetEndpoint()?.Metadata.GetMetadata<IAllowAnonymous>() is not null;
            var valid = Guid.TryParse(context.User.FindFirst(JwtTokenService.SessionClaim)?.Value, out var sessionId)
                && Guid.TryParse(context.User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value, out var userId)
                && await sessions.ValidateAsync(sessionId, userId, recordActivity: !anonymous, context.RequestAborted);
            if (!valid)
            {
                if (!anonymous)
                {
                    throw new UnauthenticatedException(AuthProblemCodes.SessionExpired, "The session has ended. Sign in again.");
                }

                context.User = new ClaimsPrincipal(new ClaimsIdentity());
            }
        }

        await _next(context);
    }
}
