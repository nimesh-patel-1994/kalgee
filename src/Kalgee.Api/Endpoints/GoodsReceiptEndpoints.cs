using Kalgee.Api.Authorization;
using Kalgee.Api.Filters;
using Kalgee.Application.Common.Paging;
using Kalgee.Application.Purchasing;
using Kalgee.Domain.Access;

namespace Kalgee.Api.Endpoints;

/// <summary>Goods receipts against purchase orders and their delivery photos (TS-026).</summary>
public static class GoodsReceiptEndpoints
{
    public static IEndpointRouteBuilder MapGoodsReceipts(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        var v1 = app.MapV1().WithTags("Purchasing");

        v1.MapGet("goods-receipts", async (
                int? page, int? pageSize, Guid? purchaseOrderId, Guid? supplierId, GoodsReceiptQueryService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.ListAsync(new GoodsReceiptQuery(page, pageSize, purchaseOrderId, supplierId), cancellationToken)))
            .WithName("listGoodsReceipts")
            .RequirePermission(ModuleCatalogue.GoodsReceipts, PermissionAction.View)
            .Produces<PageResult<GoodsReceiptSummaryDto>>()
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        v1.MapPost("goods-receipts", async (GoodsReceiptRequest request, GoodsReceiptService service, CancellationToken cancellationToken) =>
            {
                var receipt = await service.CreateAsync(request, cancellationToken);
                return Results.Created($"{V1RouteGroup.Prefix}/goods-receipts/{receipt.Id}", receipt);
            })
            .WithName("createGoodsReceipt")
            .RequirePermission(ModuleCatalogue.GoodsReceipts, PermissionAction.Create)
            .WithValidation<GoodsReceiptRequest>()
            .WithPostingIdempotency()
            .Produces<GoodsReceiptDto>(StatusCodes.Status201Created)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict)
            .Produces(StatusCodes.Status422UnprocessableEntity);

        v1.MapGet("goods-receipts/{goodsReceiptId:guid}", async (Guid goodsReceiptId, GoodsReceiptQueryService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.GetAsync(goodsReceiptId, cancellationToken)))
            .WithName("getGoodsReceipt")
            .RequirePermission(ModuleCatalogue.GoodsReceipts, PermissionAction.View)
            .Produces<GoodsReceiptDto>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound);

        v1.MapPost("goods-receipts/{goodsReceiptId:guid}/photos", async (Guid goodsReceiptId, FileIdListRequest request, GoodsReceiptService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.AddPhotosAsync(goodsReceiptId, request, cancellationToken)))
            .WithName("addGoodsReceiptPhotos")
            .RequirePermission(ModuleCatalogue.GoodsReceipts, PermissionAction.Create)
            .WithValidation<FileIdListRequest>()
            .Produces<GoodsReceiptDto>()
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status422UnprocessableEntity);

        return app;
    }
}
