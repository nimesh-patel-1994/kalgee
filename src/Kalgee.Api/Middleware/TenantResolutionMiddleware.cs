using System.Diagnostics;

using Kalgee.Application.Common;
using Kalgee.Domain.Users;
using Kalgee.Infrastructure.Security;

namespace Kalgee.Api.Middleware;

/// <summary>
/// Fills the scoped <see cref="RequestContext"/> from the access token: <c>cid</c> (company), <c>sub</c> (user), <c>sid</c> (session) and <c>rk</c> (role kind),
/// plus the address and trace id the audit trail records.
/// Anonymous requests and the Super Admin without impersonation have no company (TS-001 step 3).
/// </summary>
public sealed class TenantResolutionMiddleware
{
    private readonly RequestDelegate _next;

    public TenantResolutionMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public Task InvokeAsync(HttpContext context, RequestContext requestContext)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(requestContext);

        requestContext.CompanyId = ReadGuid(context, "cid");
        requestContext.UserId = ReadGuid(context, "sub");
        requestContext.SessionId = ReadGuid(context, "sid");
        requestContext.RoleKind = context.User.FindFirst(JwtTokenService.RoleKindClaim)?.Value switch
        {
            "super_admin" => RoleKind.SuperAdmin,
            "company_admin" => RoleKind.CompanyAdmin,
            "staff" => RoleKind.Staff,
            _ => null,
        };
        requestContext.ViaImpersonation = context.User.HasClaim(c => c.Type == JwtTokenService.ImpersonationClaim);
        requestContext.IpAddress = context.Connection.RemoteIpAddress;
        requestContext.TraceId = Activity.Current?.Id ?? context.TraceIdentifier;
        return _next(context);
    }

    private static Guid? ReadGuid(HttpContext context, string claimType) =>
        Guid.TryParse(context.User.FindFirst(claimType)?.Value, out var id) ? id : null;
}
