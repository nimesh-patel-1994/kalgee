using Kalgee.Api.Authorization;
using Kalgee.Api.Filters;
using Kalgee.Application.Access;
using Kalgee.Application.Common.Paging;

namespace Kalgee.Api.Endpoints.Platform;

/// <summary>Company Admin roles; Super Admin only (TS-003 step 2).</summary>
public static class AdminRoleEndpoints
{
    public static IEndpointRouteBuilder MapAdminRoles(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        var roles = app.MapV1().MapGroup("/platform/admin-roles").WithTags("Platform roles").RequireSuperAdmin();

        roles.MapGet(string.Empty, async (int? page, int? pageSize, AdminRoleService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.ListAsync(page, pageSize, cancellationToken)))
            .WithName("listAdminRoles")
            .Produces<PageResult<RoleSummaryDto>>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        roles.MapPost(string.Empty, async (RoleWriteRequest request, AdminRoleService service, CancellationToken cancellationToken) =>
            {
                var role = await service.CreateAsync(request, cancellationToken);
                return Results.Created($"{V1RouteGroup.Prefix}/platform/admin-roles/{role.Id}", role);
            })
            .WithName("createAdminRole")
            .WithValidation<RoleWriteRequest>()
            .WithIdempotency()
            .Produces<RoleDto>(StatusCodes.Status201Created)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status409Conflict);

        roles.MapGet("{roleId:guid}", async (Guid roleId, AdminRoleService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.GetAsync(roleId, cancellationToken)))
            .WithName("getAdminRole")
            .Produces<RoleDto>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound);

        roles.MapPut("{roleId:guid}", async (Guid roleId, RoleUpdateRequest request, AdminRoleService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.UpdateAsync(roleId, request, cancellationToken)))
            .WithName("updateAdminRole")
            .WithValidation<RoleUpdateRequest>()
            .Produces<RoleDto>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict);

        roles.MapDelete("{roleId:guid}", async (Guid roleId, AdminRoleService service, CancellationToken cancellationToken) =>
            {
                await service.DeleteAsync(roleId, cancellationToken);
                return Results.NoContent();
            })
            .WithName("deleteAdminRole")
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict);

        return app;
    }
}
