using FluentValidation;

using Kalgee.Api.Authorization;
using Kalgee.Api.Errors;
using Kalgee.Api.Filters;
using Kalgee.Api.RateLimiting;
using Kalgee.Application.Auth;
using Kalgee.Application.Auth.Dtos;
using Kalgee.Application.Common.Errors;

namespace Kalgee.Api.Endpoints;

/// <summary>Sign-in, token refresh and password recovery (TS-002 steps 3 to 5, 9 and 10).</summary>
public static class AuthEndpoints
{
    public static IEndpointRouteBuilder MapAuth(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        var auth = app.MapV1().MapGroup("/auth").WithTags("Auth");

        auth.MapPost("login", async (LoginRequest request, AuthService service, HttpContext http, CancellationToken cancellationToken) =>
            {
                var agent = http.Request.Headers.UserAgent.ToString();
                var client = new ClientInfo(agent.Length == 0 ? null : agent, http.Connection.RemoteIpAddress);
                return Respond(http.Response, await service.LoginAsync(request, client, cancellationToken));
            })
            .WithName("login")
            .AllowAnonymous()
            .RequireRateLimiting(AuthRateLimits.Login)
            .WithValidation<LoginRequest>()
            .Produces<TokenResponseDto>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status409Conflict)
            .Produces(StatusCodes.Status429TooManyRequests);

        auth.MapPost("refresh", RefreshAsync)
            .WithName("refreshToken")
            .AllowAnonymous()
            .RequireRateLimiting(AuthRateLimits.Refresh)
            .Produces<TokenResponseDto>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status409Conflict)
            .Produces(StatusCodes.Status429TooManyRequests);

        auth.MapPost("forgot", async (ForgotPasswordRequest request, ForgotIdentifierLimiter limiter, PasswordService service, HttpContext http, CancellationToken cancellationToken) =>
            {
                limiter.Take(request);
                await service.ForgotAsync(request, http.Connection.RemoteIpAddress, cancellationToken);
                return Results.Accepted();
            })
            .WithName("forgotPassword")
            .AllowAnonymous()
            .RequireRateLimiting(AuthRateLimits.Forgot)
            .WithValidation<ForgotPasswordRequest>()
            .Produces(StatusCodes.Status202Accepted)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status429TooManyRequests);

        auth.MapPost("reset", async (ResetPasswordRequest request, PasswordService service, CancellationToken cancellationToken) =>
            {
                await service.ResetAsync(request, cancellationToken);
                return Results.NoContent();
            })
            .WithName("resetPassword")
            .AllowAnonymous()
            .RequireRateLimiting(AuthRateLimits.Reset)
            .WithValidation<ResetPasswordRequest>()
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status429TooManyRequests);

        auth.MapPost("change-password", async (ChangePasswordRequest request, PasswordService service, CancellationToken cancellationToken) =>
            {
                await service.ChangeAsync(request, cancellationToken);
                return Results.NoContent();
            })
            .WithName("changePassword")
            .RequireNotImpersonating()
            .RequireAuthorization()
            .WithValidation<ChangePasswordRequest>()
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status409Conflict)
            .Produces(StatusCodes.Status422UnprocessableEntity)
            .Produces(StatusCodes.Status429TooManyRequests);

        return app;
    }

    // Mobile sends the token in the body; web sends no body and is authenticated by the cookie plus the CSRF header.
    private static async Task<IResult> RefreshAsync(RefreshRequest? request, IValidator<RefreshRequest> validator, AuthService service, HttpContext http, CancellationToken cancellationToken)
    {
        if (request is not null && !(await validator.ValidateAsync(request, cancellationToken)).IsValid)
        {
            throw new ValidationFailedException("refreshToken", "The refresh token is too long.");
        }

        var token = request?.RefreshToken;
        var fromCookie = string.IsNullOrEmpty(token);
        if (fromCookie)
        {
            token = http.Request.Cookies[RefreshCookie.Name];
            if (string.IsNullOrEmpty(token))
            {
                throw new UnauthenticatedException(ProblemCodes.RefreshTokenInvalid, "The refresh token is not valid. Sign in again.");
            }

            if (!string.Equals(http.Request.Headers[RefreshCookie.CsrfHeader], RefreshCookie.CsrfHeaderValue, StringComparison.Ordinal))
            {
                throw new AccessRefusedException(ProblemCodes.CsrfHeaderMissing, $"Send the header {RefreshCookie.CsrfHeader}: {RefreshCookie.CsrfHeaderValue}.");
            }
        }

        return Respond(http.Response, await service.RefreshAsync(token!, fromCookie, cancellationToken));
    }

    private static IResult Respond(HttpResponse response, AuthResult result)
    {
        if (result.IsWeb)
        {
            RefreshCookie.Append(response, result.RefreshToken, result.RefreshTokenExpiresAt);
        }

        return Results.Ok(result.Response);
    }
}
