using Kalgee.Application.Access;
using Kalgee.Application.Common;
using Kalgee.Application.Imports;
using Kalgee.Domain.Access;

using Microsoft.AspNetCore.Authorization;

namespace Kalgee.Api.Authorization;

/// <summary>"The caller may do <c>action</c> on the master this import or export route is about."</summary>
public sealed record EntityPermissionRequirement(PermissionAction Action) : IAuthorizationRequirement
{
    public const string CreatePolicy = "entity:create";

    public const string ExportPolicy = "entity:export";
}

/// <summary>
/// The module is the <c>{entity}</c> of the route, or the entity of the job named by <c>{jobId}</c>. An entity without a definition,
/// and a job that is not the company's own, pass here and are answered 404 by the service.
/// </summary>
public sealed class EntityPermissionHandler : AuthorizationHandler<EntityPermissionRequirement>
{
    private readonly PermissionService _permissions;
    private readonly ImportService _imports;
    private readonly ImportDefinitionRegistry _definitions;
    private readonly ICurrentUser _user;
    private readonly ITenantContext _tenant;

    public EntityPermissionHandler(
        PermissionService permissions, ImportService imports, ImportDefinitionRegistry definitions, ICurrentUser user, ITenantContext tenant)
    {
        _permissions = permissions;
        _imports = imports;
        _definitions = definitions;
        _user = user;
        _tenant = tenant;
    }

    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, EntityPermissionRequirement requirement)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(requirement);
        if (_user.UserId is not { } userId || _tenant.CompanyId is null || context.Resource is not HttpContext http)
        {
            return;
        }

        var entity = http.Request.RouteValues.TryGetValue("jobId", out var job)
            ? Guid.TryParse(job?.ToString(), out var jobId) ? await _imports.FindEntityAsync(jobId, http.RequestAborted) : null
            : http.Request.RouteValues["entity"]?.ToString();
        if (_definitions.Find(entity) is null
            || (await _permissions.GetEffectiveAsync(userId, http.RequestAborted)).Permissions.Contains(entity!, requirement.Action))
        {
            context.Succeed(requirement);
        }
    }
}
