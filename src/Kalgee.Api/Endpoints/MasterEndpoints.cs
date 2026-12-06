using Kalgee.Api.Authorization;
using Kalgee.Api.Filters;
using Kalgee.Application.Common.Paging;
using Kalgee.Application.Masters;
using Kalgee.Domain.Access;

namespace Kalgee.Api.Endpoints;

/// <summary>Catalogue masters of a company (TS-013).</summary>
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

        v1.MapGet("categories", async (int? page, int? pageSize, string? q, string? scope, Guid? parentId, bool? topLevelOnly, CategoryService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.ListAsync(new CategoryQuery(page, pageSize, q, scope, parentId, topLevelOnly), cancellationToken)))
            .WithName("listCategories")
            .RequirePermission(ModuleCatalogue.Categories, PermissionAction.View)
            .Produces<PageResult<CategoryDto>>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        v1.MapPost("categories", async (CategoryWriteRequest request, CategoryService service, CancellationToken cancellationToken) =>
            {
                var category = await service.CreateAsync(request, cancellationToken);
                return Results.Created($"{V1RouteGroup.Prefix}/categories/{category.Id}", category);
            })
            .WithName("createCategory")
            .RequirePermission(ModuleCatalogue.Categories, PermissionAction.Create)
            .WithValidation<CategoryWriteRequest>()
            .WithIdempotency()
            .Produces<CategoryDto>(StatusCodes.Status201Created)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status409Conflict)
            .Produces(StatusCodes.Status422UnprocessableEntity);

        v1.MapPut("categories/{categoryId:guid}", async (Guid categoryId, CategoryUpdateRequest request, CategoryService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.UpdateAsync(categoryId, request, cancellationToken)))
            .WithName("updateCategory")
            .RequirePermission(ModuleCatalogue.Categories, PermissionAction.Edit)
            .WithValidation<CategoryUpdateRequest>()
            .Produces<CategoryDto>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict)
            .Produces(StatusCodes.Status422UnprocessableEntity);

        v1.MapDelete("categories/{categoryId:guid}", async (Guid categoryId, CategoryService service, CancellationToken cancellationToken) =>
            {
                await service.DeleteAsync(categoryId, cancellationToken);
                return Results.NoContent();
            })
            .WithName("deleteCategory")
            .RequirePermission(ModuleCatalogue.Categories, PermissionAction.Delete)
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status422UnprocessableEntity);

        v1.MapGet("brands", async (int? page, int? pageSize, string? q, BrandService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.ListAsync(page, pageSize, q, cancellationToken)))
            .WithName("listBrands")
            .RequirePermission(ModuleCatalogue.Brands, PermissionAction.View)
            .Produces<PageResult<BrandDto>>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        v1.MapPost("brands", async (BrandWriteRequest request, BrandService service, CancellationToken cancellationToken) =>
            {
                var brand = await service.CreateAsync(request, cancellationToken);
                return Results.Created($"{V1RouteGroup.Prefix}/brands/{brand.Id}", brand);
            })
            .WithName("createBrand")
            .RequirePermission(ModuleCatalogue.Brands, PermissionAction.Create)
            .WithValidation<BrandWriteRequest>()
            .WithIdempotency()
            .Produces<BrandDto>(StatusCodes.Status201Created)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status409Conflict)
            .Produces(StatusCodes.Status422UnprocessableEntity);

        v1.MapPut("brands/{brandId:guid}", async (Guid brandId, BrandUpdateRequest request, BrandService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.UpdateAsync(brandId, request, cancellationToken)))
            .WithName("updateBrand")
            .RequirePermission(ModuleCatalogue.Brands, PermissionAction.Edit)
            .WithValidation<BrandUpdateRequest>()
            .Produces<BrandDto>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict);

        v1.MapDelete("brands/{brandId:guid}", async (Guid brandId, BrandService service, CancellationToken cancellationToken) =>
            {
                await service.DeleteAsync(brandId, cancellationToken);
                return Results.NoContent();
            })
            .WithName("deleteBrand")
            .RequirePermission(ModuleCatalogue.Brands, PermissionAction.Delete)
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status422UnprocessableEntity);

        v1.MapGet("suppliers", async (int? page, int? pageSize, string? q, bool? active, SupplierService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.ListAsync(new SupplierQuery(page, pageSize, q, active), cancellationToken)))
            .WithName("listSuppliers")
            .RequirePermission(ModuleCatalogue.Suppliers, PermissionAction.View)
            .Produces<PageResult<SupplierDto>>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        v1.MapPost("suppliers", async (SupplierWriteRequest request, SupplierService service, CancellationToken cancellationToken) =>
            {
                var supplier = await service.CreateAsync(request, cancellationToken);
                return Results.Created($"{V1RouteGroup.Prefix}/suppliers/{supplier.Id}", supplier);
            })
            .WithName("createSupplier")
            .RequirePermission(ModuleCatalogue.Suppliers, PermissionAction.Create)
            .WithValidation<SupplierWriteRequest>()
            .WithIdempotency()
            .Produces<SupplierDto>(StatusCodes.Status201Created)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status409Conflict)
            .Produces(StatusCodes.Status422UnprocessableEntity);

        v1.MapGet("suppliers/{supplierId:guid}", async (Guid supplierId, SupplierService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.GetAsync(supplierId, cancellationToken)))
            .WithName("getSupplier")
            .RequirePermission(ModuleCatalogue.Suppliers, PermissionAction.View)
            .Produces<SupplierDto>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound);

        v1.MapPut("suppliers/{supplierId:guid}", async (Guid supplierId, SupplierUpdateRequest request, SupplierService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.UpdateAsync(supplierId, request, cancellationToken)))
            .WithName("updateSupplier")
            .RequirePermission(ModuleCatalogue.Suppliers, PermissionAction.Edit)
            .WithValidation<SupplierUpdateRequest>()
            .Produces<SupplierDto>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict);

        return app;
    }
}
