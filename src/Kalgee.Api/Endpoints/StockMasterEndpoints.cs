using Kalgee.Api.Authorization;
using Kalgee.Api.Filters;
using Kalgee.Application.Alerts;
using Kalgee.Application.Common.Paging;
using Kalgee.Application.Stock;
using Kalgee.Application.StockMasters;
using Kalgee.Domain.Access;

namespace Kalgee.Api.Endpoints;

/// <summary>Raw materials, packing items and labels, their stock-in and wastage, and the alert, expiry and value views (TS-018, TS-019).</summary>
public static class StockMasterEndpoints
{
    public static IEndpointRouteBuilder MapStockMasters(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        MapRawMaterials(app);
        MapPackingItems(app);
        MapLabels(app);
        MapStockEntries(app);
        MapAlerts(app);
        return app;
    }

    private static void MapRawMaterials(IEndpointRouteBuilder app)
    {
        var v1 = app.MapV1().WithTags("RawMaterials");

        v1.MapGet("raw-materials", async (int? page, int? pageSize, string? q, bool? active, RawMaterialService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.ListAsync(page, pageSize, q, active, cancellationToken)))
            .WithName("listRawMaterials")
            .RequirePermission(ModuleCatalogue.RawMaterials, PermissionAction.View)
            .Produces<PageResult<RawMaterialDto>>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        v1.MapPost("raw-materials", async (RawMaterialWriteRequest request, RawMaterialService service, CancellationToken cancellationToken) =>
            {
                var created = await service.CreateAsync(request, cancellationToken);
                return Results.Created($"{V1RouteGroup.Prefix}/raw-materials/{created.Id}", created);
            })
            .WithName("createRawMaterial")
            .RequirePermission(ModuleCatalogue.RawMaterials, PermissionAction.Create)
            .WithValidation<RawMaterialWriteRequest>()
            .WithIdempotency()
            .Produces<RawMaterialDto>(StatusCodes.Status201Created)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict)
            .Produces(StatusCodes.Status422UnprocessableEntity);

        v1.MapPut("raw-materials/{rawMaterialId:guid}", async (Guid rawMaterialId, RawMaterialUpdateRequest request, RawMaterialService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.UpdateAsync(rawMaterialId, request, cancellationToken)))
            .WithName("updateRawMaterial")
            .RequirePermission(ModuleCatalogue.RawMaterials, PermissionAction.Edit)
            .WithValidation<RawMaterialUpdateRequest>()
            .Produces<RawMaterialDto>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict)
            .Produces(StatusCodes.Status422UnprocessableEntity);

        v1.MapGet("raw-materials/{rawMaterialId:guid}/price-history", async (Guid rawMaterialId, int? page, int? pageSize, PriceHistoryService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.GetAsync(rawMaterialId, page, pageSize, cancellationToken)))
            .WithName("getRawMaterialPriceHistory")
            .RequirePermission(ModuleCatalogue.RawMaterials, PermissionAction.View)
            .Produces<PriceHistoryDto>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound);
    }

    private static void MapPackingItems(IEndpointRouteBuilder app)
    {
        var v1 = app.MapV1().WithTags("PackingItems");

        v1.MapGet("packing-items", async (int? page, int? pageSize, string? q, string? kind, bool? active, PackingItemService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.ListAsync(page, pageSize, q, kind, active, cancellationToken)))
            .WithName("listPackingItems")
            .RequirePermission(ModuleCatalogue.PackingItems, PermissionAction.View)
            .Produces<PageResult<PackingItemDto>>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        v1.MapPost("packing-items", async (PackingItemWriteRequest request, PackingItemService service, CancellationToken cancellationToken) =>
            {
                var created = await service.CreateAsync(request, cancellationToken);
                return Results.Created($"{V1RouteGroup.Prefix}/packing-items/{created.Id}", created);
            })
            .WithName("createPackingItem")
            .RequirePermission(ModuleCatalogue.PackingItems, PermissionAction.Create)
            .WithValidation<PackingItemWriteRequest>()
            .WithIdempotency()
            .Produces<PackingItemDto>(StatusCodes.Status201Created)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict)
            .Produces(StatusCodes.Status422UnprocessableEntity);

        v1.MapPut("packing-items/{packingItemId:guid}", async (Guid packingItemId, PackingItemUpdateRequest request, PackingItemService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.UpdateAsync(packingItemId, request, cancellationToken)))
            .WithName("updatePackingItem")
            .RequirePermission(ModuleCatalogue.PackingItems, PermissionAction.Edit)
            .WithValidation<PackingItemUpdateRequest>()
            .Produces<PackingItemDto>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict)
            .Produces(StatusCodes.Status422UnprocessableEntity);
    }

    private static void MapLabels(IEndpointRouteBuilder app)
    {
        var v1 = app.MapV1().WithTags("Labels");

        v1.MapGet("labels", async (int? page, int? pageSize, string? q, Guid? productId, bool? active, LabelService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.ListAsync(page, pageSize, q, productId, active, cancellationToken)))
            .WithName("listLabels")
            .RequirePermission(ModuleCatalogue.Labels, PermissionAction.View)
            .Produces<PageResult<LabelDto>>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        v1.MapPost("labels", async (LabelWriteRequest request, LabelService service, CancellationToken cancellationToken) =>
            {
                var created = await service.CreateAsync(request, cancellationToken);
                return Results.Created($"{V1RouteGroup.Prefix}/labels/{created.Id}", created);
            })
            .WithName("createLabel")
            .RequirePermission(ModuleCatalogue.Labels, PermissionAction.Create)
            .WithValidation<LabelWriteRequest>()
            .WithIdempotency()
            .Produces<LabelDto>(StatusCodes.Status201Created)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict)
            .Produces(StatusCodes.Status422UnprocessableEntity);

        v1.MapPut("labels/{labelId:guid}", async (Guid labelId, LabelUpdateRequest request, LabelService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.UpdateAsync(labelId, request, cancellationToken)))
            .WithName("updateLabel")
            .RequirePermission(ModuleCatalogue.Labels, PermissionAction.Edit)
            .WithValidation<LabelUpdateRequest>()
            .Produces<LabelDto>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict)
            .Produces(StatusCodes.Status422UnprocessableEntity);
    }

    private static void MapStockEntries(IEndpointRouteBuilder app)
    {
        var v1 = app.MapV1().WithTags("Stock");

        v1.MapPost("stock/receipts", async (StockReceiptRequest request, StockReceiptService service, CancellationToken cancellationToken) =>
            {
                var result = await service.PostAsync(request, cancellationToken);
                return Results.Created($"{V1RouteGroup.Prefix}/stock/items/{result.StockItemId}", result);
            })
            .WithName("postStockReceipt")
            .RequirePermission(ModuleCatalogue.Stock, PermissionAction.Create)
            .WithValidation<StockReceiptRequest>()
            .WithPostingIdempotency()
            .Produces<StockPostingResultDto>(StatusCodes.Status201Created)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict)
            .Produces(StatusCodes.Status422UnprocessableEntity);

        v1.MapGet("stock/wastage", async (
                int? page, int? pageSize, DateTimeOffset? from, DateTimeOffset? to, string? itemType, string? reason,
                WastageService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.ListAsync(new WastageQuery(page, pageSize, from, to, itemType, reason), cancellationToken)))
            .WithName("listWastage")
            .RequirePermission(ModuleCatalogue.Stock, PermissionAction.View)
            .Produces<PageResult<WastageEntryDto>>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        v1.MapPost("stock/wastage", async (WastageRequest request, WastageService service, CancellationToken cancellationToken) =>
            {
                var (adjustment, status) = await service.RecordAsync(request, cancellationToken);
                return status == StatusCodes.Status201Created
                    ? Results.Created($"{V1RouteGroup.Prefix}/stock/wastage", adjustment)
                    : Results.Accepted($"{V1RouteGroup.Prefix}/stock/adjustments", adjustment);
            })
            .WithName("recordWastage")
            .RequirePermission(ModuleCatalogue.Stock, PermissionAction.Edit)
            .WithValidation<WastageRequest>()
            .WithPostingIdempotency()
            .Produces<StockAdjustmentDto>(StatusCodes.Status201Created)
            .Produces<StockAdjustmentDto>(StatusCodes.Status202Accepted)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict)
            .Produces(StatusCodes.Status422UnprocessableEntity);

        v1.MapPut("stock/items/{stockItemId:guid}/thresholds", async (Guid stockItemId, StockThresholdsUpdate request, StockThresholdService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.SetAsync(stockItemId, request, cancellationToken)))
            .WithName("setStockThresholds")
            .RequirePermission(ModuleCatalogue.Stock, PermissionAction.Edit)
            .WithValidation<StockThresholdsUpdate>()
            .Produces<StockItemSummaryDto>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict);

        v1.MapGet("stock/expiry", async (
                int? page, int? pageSize, int? withinDays, bool? includeExpired, string? itemType, ExpiryQueryService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.ListAsync(page, pageSize, withinDays, includeExpired, itemType, cancellationToken)))
            .WithName("listBatchExpiry")
            .RequirePermission(ModuleCatalogue.Stock, PermissionAction.View)
            .Produces<PageResult<ExpiryEntryDto>>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        v1.MapGet("stock/valuation", async (int? page, int? pageSize, string? itemType, ValuationService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.GetAsync(page, pageSize, itemType, cancellationToken)))
            .WithName("getStockValuation")
            .RequirePermission(ModuleCatalogue.Stock, PermissionAction.View)
            .Produces<StockValuationDto>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);
    }

    private static void MapAlerts(IEndpointRouteBuilder app)
    {
        var v1 = app.MapV1().WithTags("Alerts");

        v1.MapGet("alerts", async (int? page, int? pageSize, string? status, string? kind, string? itemType, AlertService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.ListAsync(page, pageSize, status, kind, itemType, cancellationToken)))
            .WithName("listAlerts")
            .RequirePermission(ModuleCatalogue.Alerts, PermissionAction.View)
            .Produces<PageResult<StockAlertDto>>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        v1.MapPost("alerts/{alertId:guid}/acknowledge", async (Guid alertId, AlertService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.AcknowledgeAsync(alertId, cancellationToken)))
            .WithName("acknowledgeAlert")
            .RequirePermission(ModuleCatalogue.Alerts, PermissionAction.Edit)
            .Produces<StockAlertDto>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound);
    }
}
