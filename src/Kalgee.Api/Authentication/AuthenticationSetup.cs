using Kalgee.Application.Auth;
using Kalgee.Application.Common;
using Kalgee.Infrastructure.Security;

using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;

namespace Kalgee.Api.Authentication;

public static class AuthenticationSetup
{
    /// <summary>
    /// Bearer authentication with the HS256 rules of <see cref="JwtTokenService"/> (SEC-BE-003).
    /// The policies are in <c>AddKalgeeAuthorization</c>.
    /// </summary>
    public static IServiceCollection AddKalgeeAuthentication(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<IOptions<AuthOptions>, IClock>((jwt, auth, clock) =>
            {
                jwt.MapInboundClaims = false;
                // The WWW-Authenticate header does not say why a token was refused.
                jwt.IncludeErrorDetails = false;
                jwt.TokenValidationParameters = JwtTokenService.CreateValidationParameters(auth.Value, clock);
            });
        return services;
    }
}
