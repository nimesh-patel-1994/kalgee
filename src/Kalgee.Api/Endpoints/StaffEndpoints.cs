using Kalgee.Api.Authorization;
using Kalgee.Api.Filters;
using Kalgee.Application.Common.Paging;
using Kalgee.Application.Staff;
using Kalgee.Domain.Access;

namespace Kalgee.Api.Endpoints;

/// <summary>Staff users of a company (TS-003 step 8).</summary>
public static class StaffEndpoints
{
    public static IEndpointRouteBuilder MapStaff(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        var staff = app.MapV1().MapGroup("/staff").WithTags("Staff");

        staff.MapGet(string.Empty, async (int? page, int? pageSize, string? q, string? status, Guid? roleId, string? sort, StaffService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.ListAsync(new StaffQuery(page, pageSize, q, status, roleId, sort), cancellationToken)))
            .WithName("listStaff")
            .RequirePermission(ModuleCatalogue.Staff, PermissionAction.View)
            .Produces<PageResult<StaffSummaryDto>>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        staff.MapPost(string.Empty, async (StaffCreateRequest request, StaffService service, CancellationToken cancellationToken) =>
            {
                var user = await service.CreateAsync(request, cancellationToken);
                return Results.Created($"{V1RouteGroup.Prefix}/staff/{user.Id}", user);
            })
            .WithName("createStaff")
            .RequirePermission(ModuleCatalogue.Staff, PermissionAction.Create)
            .WithValidation<StaffCreateRequest>()
            .WithIdempotency()
            .Produces<StaffDto>(StatusCodes.Status201Created)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict)
            .Produces(StatusCodes.Status422UnprocessableEntity);

        staff.MapGet("{userId:guid}", async (Guid userId, StaffService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.GetAsync(userId, cancellationToken)))
            .WithName("getStaff")
            .RequirePermission(ModuleCatalogue.Staff, PermissionAction.View)
            .Produces<StaffDto>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound);

        staff.MapPatch("{userId:guid}", async (Guid userId, StaffUpdateRequest request, StaffService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.UpdateAsync(userId, request, cancellationToken)))
            .WithName("updateStaff")
            .RequirePermission(ModuleCatalogue.Staff, PermissionAction.Edit)
            .WithValidation<StaffUpdateRequest>()
            .Produces<StaffDto>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict)
            .Produces(StatusCodes.Status422UnprocessableEntity);

        staff.MapPost("{userId:guid}/deactivate", async (Guid userId, VersionOnlyRequest request, StaffService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.DeactivateAsync(userId, request.Version, cancellationToken)))
            .WithName("deactivateStaff")
            .RequirePermission(ModuleCatalogue.Staff, PermissionAction.Edit)
            .WithValidation<VersionOnlyRequest>()
            .Produces<StaffDto>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict)
            .Produces(StatusCodes.Status422UnprocessableEntity);

        staff.MapPost("{userId:guid}/activate", async (Guid userId, VersionOnlyRequest request, StaffService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.ActivateAsync(userId, request.Version, cancellationToken)))
            .WithName("activateStaff")
            .RequirePermission(ModuleCatalogue.Staff, PermissionAction.Edit)
            .WithValidation<VersionOnlyRequest>()
            .Produces<StaffDto>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict)
            .Produces(StatusCodes.Status422UnprocessableEntity);

        return app;
    }
}
