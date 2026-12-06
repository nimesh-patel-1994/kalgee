using Kalgee.Api.Authorization;
using Kalgee.Api.Filters;
using Kalgee.Application.Common.Paging;
using Kalgee.Application.Products;
using Kalgee.Domain.Access;

namespace Kalgee.Api.Endpoints;

/// <summary>Products, their images and defaults (TS-016). The tax default applied to products is mapped with the tax endpoints.</summary>
public static class ProductEndpoints
{
    public static IEndpointRouteBuilder MapProducts(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        var v1 = app.MapV1().WithTags("Products");

        v1.MapGet("products/defaults", async (ProductQueryService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.GetDefaultsAsync(cancellationToken)))
            .WithName("getProductDefaults")
            .RequirePermission(ModuleCatalogue.Products, PermissionAction.View)
            .Produces<ProductDefaultsDto>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        v1.MapGet("products", async (
                int? page, int? pageSize, string? q, string? fields, Guid? categoryId, bool? active, bool? visibleOnWebsite, string? sort,
                ProductQueryService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.ListAsync(new ProductQuery(page, pageSize, q, fields, categoryId, active, visibleOnWebsite, sort), cancellationToken)))
            .WithName("listProducts")
            .RequirePermission(ModuleCatalogue.Products, PermissionAction.View)
            .Produces<PageResult<ProductSummaryDto>>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        v1.MapPost("products", async (ProductWriteRequest request, ProductService service, CancellationToken cancellationToken) =>
            {
                var product = await service.CreateAsync(request, cancellationToken);
                return Results.Created($"{V1RouteGroup.Prefix}/products/{product.Id}", product);
            })
            .WithName("createProduct")
            .RequirePermission(ModuleCatalogue.Products, PermissionAction.Create)
            .WithValidation<ProductWriteRequest>()
            .WithIdempotency()
            .Produces<ProductDto>(StatusCodes.Status201Created)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict)
            .Produces(StatusCodes.Status422UnprocessableEntity);

        v1.MapGet("products/{productId:guid}", async (Guid productId, ProductQueryService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.GetAsync(productId, cancellationToken)))
            .WithName("getProduct")
            .RequirePermission(ModuleCatalogue.Products, PermissionAction.View)
            .Produces<ProductDto>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound);

        v1.MapPut("products/{productId:guid}", async (Guid productId, ProductUpdateRequest request, ProductService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.UpdateAsync(productId, request, cancellationToken)))
            .WithName("updateProduct")
            .RequirePermission(ModuleCatalogue.Products, PermissionAction.Edit)
            .WithValidation<ProductUpdateRequest>()
            .Produces<ProductDto>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict)
            .Produces(StatusCodes.Status422UnprocessableEntity);

        v1.MapDelete("products/{productId:guid}", async (Guid productId, ProductService service, CancellationToken cancellationToken) =>
            {
                await service.DeleteAsync(productId, cancellationToken);
                return Results.NoContent();
            })
            .WithName("deleteProduct")
            .RequirePermission(ModuleCatalogue.Products, PermissionAction.Delete)
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status422UnprocessableEntity);

        v1.MapPut("products/{productId:guid}/images", async (Guid productId, ProductImagesUpdateRequest request, ProductImageService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.SetAsync(productId, request, cancellationToken)))
            .WithName("setProductImages")
            .RequirePermission(ModuleCatalogue.Products, PermissionAction.Edit)
            .WithValidation<ProductImagesUpdateRequest>()
            .Produces<ProductDto>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict);

        return app;
    }
}
