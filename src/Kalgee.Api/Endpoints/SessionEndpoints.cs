using Kalgee.Api.Authorization;
using Kalgee.Application.Auth;
using Kalgee.Application.Auth.Dtos;
using Kalgee.Application.Common;
using Kalgee.Application.Common.Paging;
using Kalgee.Application.Companies;
using Kalgee.Infrastructure.Security;

namespace Kalgee.Api.Endpoints;

/// <summary>The signed-in user's device sessions: list and log out (TS-002 step 7).</summary>
public static class SessionEndpoints
{
    public static IEndpointRouteBuilder MapSessions(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        var auth = app.MapV1().MapGroup("/auth").WithTags("Auth").RequireAuthorization();

        auth.MapPost("logout", async (HttpContext http, SessionService service, ImpersonationService impersonation, CancellationToken cancellationToken) =>
            {
                // A 'login as' token logs out only its own session: the refresh cookie of the browser is the Super Admin's
                // own account, which that token cannot touch (the NotImpersonating rule).
                if (http.User.HasClaim(c => c.Type == JwtTokenService.ImpersonationClaim))
                {
                    await impersonation.EndAsync(cancellationToken);
                }
                else
                {
                    await service.LogoutAsync(cancellationToken);
                    RefreshCookie.Expire(http.Response);
                }

                return Results.NoContent();
            })
            .WithName("logout")
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status401Unauthorized);

        auth.MapPost("logout-all", async (SessionService service, HttpResponse response, CancellationToken cancellationToken) =>
            {
                await service.LogoutAllAsync(cancellationToken);
                RefreshCookie.Expire(response);
                return Results.NoContent();
            })
            .WithName("logoutAll")
            .RequireNotImpersonating()
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        auth.MapGet("sessions", async (int? page, int? pageSize, SessionService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.ListAsync(page, pageSize, cancellationToken)))
            .WithName("listSessions")
            .RequireNotImpersonating()
            .Produces<PageResult<SessionDto>>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        auth.MapDelete("sessions/{sessionId:guid}", async (Guid sessionId, SessionService service, ICurrentUser user, HttpResponse response, CancellationToken cancellationToken) =>
            {
                await service.RevokeAsync(sessionId, cancellationToken);
                if (sessionId == user.SessionId)
                {
                    RefreshCookie.Expire(response);
                }

                return Results.NoContent();
            })
            .WithName("revokeSession")
            .RequireNotImpersonating()
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound);

        return app;
    }
}
