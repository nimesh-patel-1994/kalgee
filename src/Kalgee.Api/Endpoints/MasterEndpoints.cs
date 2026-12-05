using Kalgee.Api.Authorization;
using Kalgee.Api.Filters;
using Kalgee.Application.Common.Paging;
using Kalgee.Application.Masters;
using Kalgee.Domain.Access;

namespace Kalgee.Api.Endpoints;

/// <summary>Catalogue masters of a company (TS-013); units and conversions.</summary>
public static class MasterEndpoints
{
    public static IEndpointRouteBuilder MapMasters(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        var v1 = app.MapV1().WithTags("Masters");

        v1.MapGet("units", async (int? page, int? pageSize, string? q, UnitService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.ListAsync(page, pageSize, q, cancellationToken)))
            .WithName("listUnits")
            .RequirePermission(ModuleCatalogue.Units, PermissionAction.View)
            .Produces<PageResult<UnitDto>>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        v1.MapPost("units", async (UnitWriteRequest request, UnitService service, CancellationToken cancellationToken) =>
            {
                var unit = await service.CreateAsync(request, cancellationToken);
                return Results.Created($"{V1RouteGroup.Prefix}/units/{unit.Id}", unit);
            })
            .WithName("createUnit")
            .RequirePermission(ModuleCatalogue.Units, PermissionAction.Create)
            .WithValidation<UnitWriteRequest>()
            .WithIdempotency()
            .Produces<UnitDto>(StatusCodes.Status201Created)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status409Conflict)
            .Produces(StatusCodes.Status422UnprocessableEntity);

        v1.MapPut("units/{unitId:guid}", async (Guid unitId, UnitUpdateRequest request, UnitService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.UpdateAsync(unitId, request, cancellationToken)))
            .WithName("updateUnit")
            .RequirePermission(ModuleCatalogue.Units, PermissionAction.Edit)
            .WithValidation<UnitUpdateRequest>()
            .Produces<UnitDto>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict);

        v1.MapDelete("units/{unitId:guid}", async (Guid unitId, UnitService service, CancellationToken cancellationToken) =>
            {
                await service.DeleteAsync(unitId, cancellationToken);
                return Results.NoContent();
            })
            .WithName("deleteUnit")
            .RequirePermission(ModuleCatalogue.Units, PermissionAction.Delete)
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status422UnprocessableEntity);

        v1.MapGet("unit-conversions", async (int? page, int? pageSize, UnitService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.ListConversionsAsync(page, pageSize, cancellationToken)))
            .WithName("listUnitConversions")
            .RequirePermission(ModuleCatalogue.Units, PermissionAction.View)
            .Produces<PageResult<UnitConversionDto>>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        v1.MapPost("unit-conversions", async (UnitConversionWriteRequest request, UnitService service, CancellationToken cancellationToken) =>
            {
                var conversion = await service.CreateConversionAsync(request, cancellationToken);
                return Results.Created($"{V1RouteGroup.Prefix}/unit-conversions/{conversion.Id}", conversion);
            })
            .WithName("createUnitConversion")
            .RequirePermission(ModuleCatalogue.Units, PermissionAction.Create)
            .WithValidation<UnitConversionWriteRequest>()
            .WithIdempotency()
            .Produces<UnitConversionDto>(StatusCodes.Status201Created)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict)
            .Produces(StatusCodes.Status422UnprocessableEntity);

        v1.MapDelete("unit-conversions/{conversionId:guid}", async (Guid conversionId, UnitService service, CancellationToken cancellationToken) =>
            {
                await service.DeleteConversionAsync(conversionId, cancellationToken);
                return Results.NoContent();
            })
            .WithName("deleteUnitConversion")
            .RequirePermission(ModuleCatalogue.Units, PermissionAction.Delete)
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound);

        v1.MapGet("units/convert", async (decimal quantity, Guid fromUnitId, Guid toUnitId, UnitService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.ConvertAsync(quantity, fromUnitId, toUnitId, cancellationToken)))
            .WithName("convertUnits")
            .RequirePermission(ModuleCatalogue.Units, PermissionAction.View)
            .Produces<UnitConversionResultDto>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status422UnprocessableEntity);

        return app;
    }
}
