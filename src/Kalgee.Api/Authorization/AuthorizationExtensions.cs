using Kalgee.Application.Audit;
using Kalgee.Application.Auth;
using Kalgee.Application.Common;
using Kalgee.Domain.Access;
using Kalgee.Domain.Users;
using Kalgee.Infrastructure.Security;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;
using Microsoft.Extensions.Caching.Memory;

namespace Kalgee.Api.Authorization;

public static class AuthorizationExtensions
{
    public const string SuperAdminPolicy = "SuperAdmin";
    public const string CompanyAdminPolicy = "CompanyAdmin";
    public const string CompanySetupPolicy = "CompanySetup";
    public const string ImpersonationPolicy = "Impersonation";
    public const string NotImpersonatingPolicy = "NotImpersonating";

    /// <summary>The permission and role-kind policies; the fallback still closes every endpoint without one (SEC-BE-006).</summary>
    public static IServiceCollection AddKalgeeAuthorization(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddAuthorizationBuilder()
            .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build())
            // An impersonation token (claim act) cannot call platform endpoints.
            .AddPolicy(SuperAdminPolicy, policy => policy
                .RequireAuthenticatedUser()
                .RequireClaim(JwtTokenService.RoleKindClaim, JwtTokenService.ToClaim(RoleKind.SuperAdmin))
                .RequireAssertion(context => !context.User.HasClaim(c => c.Type == JwtTokenService.ImpersonationClaim)))
            .AddPolicy(ImpersonationPolicy, policy => policy
                .RequireAuthenticatedUser()
                .RequireClaim(JwtTokenService.RoleKindClaim, JwtTokenService.ToClaim(RoleKind.SuperAdmin))
                .RequireClaim(JwtTokenService.ImpersonationClaim))
            // The own account of the Super Admin is out of reach of a 'login as' token.
            .AddPolicy(NotImpersonatingPolicy, policy => policy
                .RequireAuthenticatedUser()
                .RequireAssertion(context => !context.User.HasClaim(c => c.Type == JwtTokenService.ImpersonationClaim)))
            // The Company Admin, or the Super Admin logged in as the company (TS-012 step 9). Never staff.
            .AddPolicy(CompanySetupPolicy, policy => policy
                .RequireAuthenticatedUser()
                .RequireAssertion(context => context.User.HasClaim(c => c.Type == JwtTokenService.ImpersonationClaim)
                    || context.User.HasClaim(JwtTokenService.RoleKindClaim, JwtTokenService.ToClaim(RoleKind.CompanyAdmin))))
            // <entity>:create or <entity>:export, the entity read from the route or from the import job (TS-015, SEC-BE-018).
            .AddPolicy(EntityPermissionRequirement.CreatePolicy, policy => policy
                .RequireAuthenticatedUser()
                .AddRequirements(new EntityPermissionRequirement(PermissionAction.Create)))
            .AddPolicy(EntityPermissionRequirement.ExportPolicy, policy => policy
                .RequireAuthenticatedUser()
                .AddRequirements(new EntityPermissionRequirement(PermissionAction.Export)))
            .AddPolicy(CompanyAdminPolicy, policy => policy
                .RequireAuthenticatedUser()
                .RequireClaim(JwtTokenService.RoleKindClaim, JwtTokenService.ToClaim(RoleKind.CompanyAdmin)));
        services.AddSingleton<IAuthorizationPolicyProvider, PermissionPolicyProvider>();
        services.AddScoped<IAuthorizationHandler, PermissionRequirementHandler>();
        services.AddScoped<IAuthorizationHandler, EntityPermissionHandler>();
        services.AddSingleton<IAuthorizationMiddlewareResultHandler, AuditingAuthorizationResultHandler>();
        return services;
    }

    /// <summary>The caller needs <paramref name="action"/> on <paramref name="module"/>; otherwise 403 <c>forbidden</c>.</summary>
    public static RouteHandlerBuilder RequirePermission(this RouteHandlerBuilder builder, string module, PermissionAction action) =>
        builder.RequireAuthorization(PermissionPolicyProvider.PolicyName(module, action));

    public static TBuilder RequireSuperAdmin<TBuilder>(this TBuilder builder)
        where TBuilder : IEndpointConventionBuilder =>
        builder.RequireAuthorization(SuperAdminPolicy);

    /// <summary>Only a 'login as' token (to end it).</summary>
    public static TBuilder RequireImpersonation<TBuilder>(this TBuilder builder)
        where TBuilder : IEndpointConventionBuilder =>
        builder.RequireAuthorization(ImpersonationPolicy);

    /// <summary>The signed-in person's own account: refused to a 'login as' token.</summary>
    public static TBuilder RequireNotImpersonating<TBuilder>(this TBuilder builder)
        where TBuilder : IEndpointConventionBuilder =>
        builder.RequireAuthorization(NotImpersonatingPolicy);

    /// <summary>For the company setup (TS-012): the Company Admin, also through a 'login as' token; staff are refused.</summary>
    public static TBuilder RequireCompanySetup<TBuilder>(this TBuilder builder)
        where TBuilder : IEndpointConventionBuilder =>
        builder.RequireAuthorization(CompanySetupPolicy);

    /// <summary>For the Company Admin alone, never through a 'login as' token (the company's subscription billing, approvals).</summary>
    public static TBuilder RequireCompanyAdmin<TBuilder>(this TBuilder builder)
        where TBuilder : IEndpointConventionBuilder =>
        builder.RequireAuthorization(CompanyAdminPolicy);
}

/// <summary>
/// Records a refused permission in the audit trail (SEC-005), at most once a minute per user and route, then answers as usual.
/// A failed write is logged and never changes the answer.
/// </summary>
public sealed partial class AuditingAuthorizationResultHandler : IAuthorizationMiddlewareResultHandler
{
    private static readonly TimeSpan RepeatWindow = TimeSpan.FromMinutes(1);

    private readonly AuthorizationMiddlewareResultHandler _default = new();
    private readonly IMemoryCache _recorded;
    private readonly IClock _clock;
    private readonly ILogger<AuditingAuthorizationResultHandler> _logger;

    public AuditingAuthorizationResultHandler(IMemoryCache recorded, IClock clock, ILogger<AuditingAuthorizationResultHandler> logger)
    {
        _recorded = recorded;
        _clock = clock;
        _logger = logger;
    }

    public async Task HandleAsync(RequestDelegate next, HttpContext context, AuthorizationPolicy policy, PolicyAuthorizationResult authorizeResult)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(authorizeResult);
        if (authorizeResult.Forbidden)
        {
            var user = context.RequestServices.GetRequiredService<ICurrentUser>();
            var route = (context.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText;
            var target = $"{context.Request.Method} {route}";
            var key = (SecurityEvents.PermissionDenied, user.UserId, target);
            var now = _clock.UtcNow;
            if (!_recorded.TryGetValue(key, out DateTimeOffset last) || now - last >= RepeatWindow)
            {
                _recorded.Set(key, now, RepeatWindow);
                try
                {
                    // Not cancellable: a caller who hangs up must not keep the refusal out of the trail.
                    await context.RequestServices.GetRequiredService<IAuditWriter>().WriteAsync(
                        new SecurityEvent(SecurityEvents.PermissionDenied, user.UserId, null) { SessionId = user.SessionId, Target = target },
                        CancellationToken.None);
                }
                catch (Exception failure) when (failure is not OperationCanceledException)
                {
                    _recorded.Remove(key);
                    LogAuditFailed(failure.GetType().FullName ?? "Exception", target);
                }
            }
        }

        await _default.HandleAsync(next, context, policy, authorizeResult);
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "The refused permission for {Target} was not recorded: {ExceptionType}")]
    private partial void LogAuditFailed(string exceptionType, string target);
}
