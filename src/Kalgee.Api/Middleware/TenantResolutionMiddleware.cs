using Kalgee.Application.Common;

namespace Kalgee.Api.Middleware;

/// <summary>
/// Fills the scoped <see cref="RequestContext"/> from the access token: <c>cid</c> (company), <c>sub</c> (user) and <c>sid</c> (session).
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
        return _next(context);
    }

    private static Guid? ReadGuid(HttpContext context, string claimType) =>
        Guid.TryParse(context.User.FindFirst(claimType)?.Value, out var id) ? id : null;
}
