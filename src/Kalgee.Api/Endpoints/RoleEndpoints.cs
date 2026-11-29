using Kalgee.Api.Authorization;
using Kalgee.Api.Filters;
using Kalgee.Application.Access;
using Kalgee.Application.Common.Paging;
using Kalgee.Domain.Access;

namespace Kalgee.Api.Endpoints;

/// <summary>The module catalogue and the staff roles of a company (TS-003).</summary>
public static class RoleEndpoints
{
    public static IEndpointRouteBuilder MapRoles(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        var v1 = app.MapV1().WithTags("Roles");

        v1.MapGet("modules", async (int? page, int? pageSize, RoleService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.ListModulesAsync(page, pageSize, cancellationToken)))
            .WithName("listModules")
            .RequireAuthorization()
            .Produces<PageResult<ModuleDto>>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized);

        v1.MapGet("roles", async (int? page, int? pageSize, string? q, string? sort, RoleService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.ListAsync(page, pageSize, q, sort, cancellationToken)))
            .WithName("listRoles")
            .RequirePermission(ModuleCatalogue.Roles, PermissionAction.View)
            .Produces<PageResult<RoleSummaryDto>>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        v1.MapPost("roles", async (RoleWriteRequest request, RoleService service, CancellationToken cancellationToken) =>
            {
                var role = await service.CreateAsync(request, cancellationToken);
                return Results.Created($"{V1RouteGroup.Prefix}/roles/{role.Id}", role);
            })
            .WithName("createRole")
            .RequirePermission(ModuleCatalogue.Roles, PermissionAction.Create)
            .WithValidation<RoleWriteRequest>()
            .WithIdempotency()
            .Produces<RoleDto>(StatusCodes.Status201Created)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status409Conflict)
            .Produces(StatusCodes.Status422UnprocessableEntity);

        v1.MapGet("roles/{roleId:guid}", async (Guid roleId, RoleService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.GetAsync(roleId, cancellationToken)))
            .WithName("getRole")
            .RequirePermission(ModuleCatalogue.Roles, PermissionAction.View)
            .Produces<RoleDto>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound);

        v1.MapPut("roles/{roleId:guid}", async (Guid roleId, RoleUpdateRequest request, RoleService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.UpdateAsync(roleId, request, cancellationToken)))
            .WithName("updateRole")
            .RequirePermission(ModuleCatalogue.Roles, PermissionAction.Edit)
            .WithValidation<RoleUpdateRequest>()
            .Produces<RoleDto>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict)
            .Produces(StatusCodes.Status422UnprocessableEntity);

        v1.MapDelete("roles/{roleId:guid}", async (Guid roleId, RoleService service, CancellationToken cancellationToken) =>
            {
                await service.DeleteAsync(roleId, cancellationToken);
                return Results.NoContent();
            })
            .WithName("deleteRole")
            .RequirePermission(ModuleCatalogue.Roles, PermissionAction.Delete)
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict);

        return app;
    }
}
