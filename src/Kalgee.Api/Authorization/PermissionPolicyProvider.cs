using Kalgee.Application.Access;
using Kalgee.Application.Common;
using Kalgee.Domain.Access;

using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;

namespace Kalgee.Api.Authorization;

/// <summary>"The caller may do <c>action</c> on <c>module</c>".</summary>
public sealed record PermissionRequirement(string Module, PermissionAction Action) : IAuthorizationRequirement;

/// <summary>Builds the policy <c>perm:&lt;module&gt;:&lt;action&gt;</c> on demand (TS-003 step 6).</summary>
public sealed class PermissionPolicyProvider : DefaultAuthorizationPolicyProvider
{
    public const string Prefix = "perm:";

    public PermissionPolicyProvider(IOptions<AuthorizationOptions> options)
        : base(options)
    {
    }

    public static string PolicyName(string module, PermissionAction action) => Prefix + new Grant(module, action);

    public override async Task<AuthorizationPolicy?> GetPolicyAsync(string policyName)
    {
        ArgumentNullException.ThrowIfNull(policyName);
        if (policyName.Split(':') is ["perm", var module, var action] && Enum.TryParse<PermissionAction>(action, ignoreCase: true, out var parsed))
        {
            return new AuthorizationPolicyBuilder()
                .RequireAuthenticatedUser()
                .AddRequirements(new PermissionRequirement(module, parsed))
                .Build();
        }

        return await base.GetPolicyAsync(policyName);
    }
}

/// <summary>
/// Checks the effective permissions of the caller on every request (they are not in the token, SEC-BE-006). Module permissions
/// are company permissions, so a caller without a company (the Super Admin outside 'login as') never has them.
/// </summary>
public sealed class PermissionRequirementHandler : AuthorizationHandler<PermissionRequirement>
{
    private readonly PermissionService _permissions;
    private readonly ICurrentUser _user;
    private readonly ITenantContext _tenant;

    public PermissionRequirementHandler(PermissionService permissions, ICurrentUser user, ITenantContext tenant)
    {
        _permissions = permissions;
        _user = user;
        _tenant = tenant;
    }

    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, PermissionRequirement requirement)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(requirement);
        if (_user.UserId is not { } userId || _tenant.CompanyId is null)
        {
            return;
        }

        var cancellation = (context.Resource as HttpContext)?.RequestAborted ?? CancellationToken.None;
        var effective = await _permissions.GetEffectiveAsync(userId, cancellation);
        if (effective.Permissions.Contains(requirement.Module, requirement.Action))
        {
            context.Succeed(requirement);
        }
    }
}
