using Kalgee.Api.Authorization;
using Kalgee.Api.Filters;
using Kalgee.Application.Common.Paging;
using Kalgee.Application.Staff;
using Kalgee.Application.Subscriptions;

namespace Kalgee.Api.Endpoints.Platform;

/// <summary>Plans (TS-008). Super Admin only; impersonation tokens are refused.</summary>
public static class PlanEndpoints
{
    public static IEndpointRouteBuilder MapPlans(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        var plans = app.MapV1().MapGroup("/platform/plans").WithTags("Subscriptions").RequireSuperAdmin();

        plans.MapGet(string.Empty, async (int? page, int? pageSize, string? q, string? planType, bool? includeArchived, PlanService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.ListAsync(new PlanListQuery(page, pageSize, q, planType, includeArchived), cancellationToken)))
            .WithName("listPlans")
            .Produces<PageResult<PlanDto>>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        plans.MapPost(string.Empty, async (PlanWriteRequest request, PlanService service, CancellationToken cancellationToken) =>
            {
                var plan = await service.CreateAsync(request, cancellationToken);
                return Results.Created($"{V1RouteGroup.Prefix}/platform/plans/{plan.Id}", plan);
            })
            .WithName("createPlan")
            .WithValidation<PlanWriteRequest>()
            .WithIdempotency()
            .Produces<PlanDto>(StatusCodes.Status201Created)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status409Conflict)
            .Produces(StatusCodes.Status422UnprocessableEntity);

        plans.MapGet("{planId:guid}", async (Guid planId, PlanService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.GetAsync(planId, cancellationToken)))
            .WithName("getPlan")
            .Produces<PlanDto>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound);

        plans.MapPut("{planId:guid}", async (Guid planId, PlanUpdateRequest request, PlanService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.UpdateAsync(planId, request, cancellationToken)))
            .WithName("updatePlan")
            .WithValidation<PlanUpdateRequest>()
            .Produces<PlanDto>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict)
            .Produces(StatusCodes.Status422UnprocessableEntity);

        plans.MapPost("{planId:guid}/archive", async (Guid planId, VersionOnlyRequest request, PlanService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.ArchiveAsync(planId, request.Version, cancellationToken)))
            .WithName("archivePlan")
            .WithValidation<VersionOnlyRequest>()
            .Produces<PlanDto>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict);

        return app;
    }
}
