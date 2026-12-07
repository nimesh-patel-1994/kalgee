using Kalgee.Api.Authorization;
using Kalgee.Api.Filters;
using Kalgee.Application.Approvals;
using Kalgee.Application.Common.Paging;
using Kalgee.Application.Stock;
using Kalgee.Domain.Access;

namespace Kalgee.Api.Endpoints;

/// <summary>Stock on hand, the ledger, opening stock, adjustments and the approval inbox (TS-017).</summary>
public static class StockEndpoints
{
    public static IEndpointRouteBuilder MapStock(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        var v1 = app.MapV1().WithTags("Stock");

        v1.MapGet("stock/items", async (
                string? itemType, int? page, int? pageSize, string? q, string? fields, bool? belowMinimum, string? sort,
                StockQueryService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.ListAsync(new StockItemQuery(itemType, page, pageSize, q, fields, belowMinimum, sort), cancellationToken)))
            .WithName("listStockItems")
            .RequirePermission(ModuleCatalogue.Stock, PermissionAction.View)
            .Produces<PageResult<StockItemSummaryDto>>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        v1.MapGet("stock/items/{stockItemId:guid}", async (Guid stockItemId, bool? includeEmpty, StockQueryService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.GetAsync(stockItemId, includeEmpty ?? false, cancellationToken)))
            .WithName("getStockItem")
            .RequirePermission(ModuleCatalogue.Stock, PermissionAction.View)
            .Produces<StockItemDetailDto>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound);

        v1.MapGet("stock/items/{stockItemId:guid}/movements", async (
                Guid stockItemId, int? page, int? pageSize, DateTimeOffset? from, DateTimeOffset? to, string? source,
                StockQueryService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.MovementsAsync(stockItemId, new StockMovementQuery(page, pageSize, from, to, source), cancellationToken)))
            .WithName("listStockMovements")
            .RequirePermission(ModuleCatalogue.Stock, PermissionAction.View)
            .Produces<PageResult<StockMovementDto>>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound);

        v1.MapGet("stock/items/{stockItemId:guid}/allocation-preview", async (
                Guid stockItemId, decimal quantity, Guid? holdingId, StockQueryService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.PreviewAsync(stockItemId, quantity, holdingId, cancellationToken)))
            .WithName("previewStockAllocation")
            .RequirePermission(ModuleCatalogue.Stock, PermissionAction.View)
            .Produces<AllocationPreviewDto>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound);

        v1.MapPost("stock/opening", async (OpeningStockRequest request, OpeningStockService service, CancellationToken cancellationToken) =>
            {
                var result = await service.PostAsync(request, cancellationToken);
                return Results.Created($"{V1RouteGroup.Prefix}/stock/items/{result.StockItemId}", result);
            })
            .WithName("postOpeningStock")
            .RequirePermission(ModuleCatalogue.Stock, PermissionAction.Create)
            .WithValidation<OpeningStockRequest>()
            .WithPostingIdempotency()
            .Produces<StockPostingResultDto>(StatusCodes.Status201Created)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict)
            .Produces(StatusCodes.Status422UnprocessableEntity);

        v1.MapGet("stock/adjustments", async (
                int? page, int? pageSize, string? status, string? kind, Guid? stockItemId, AdjustmentService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.ListAsync(new StockAdjustmentQuery(page, pageSize, status, kind, stockItemId), cancellationToken)))
            .WithName("listStockAdjustments")
            .RequirePermission(ModuleCatalogue.Stock, PermissionAction.View)
            .Produces<PageResult<StockAdjustmentDto>>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        v1.MapPost("stock/adjustments", async (StockAdjustmentRequest request, AdjustmentService service, CancellationToken cancellationToken) =>
            {
                var (adjustment, status) = await service.CreateAsync(request, cancellationToken);
                return status == StatusCodes.Status201Created
                    ? Results.Created($"{V1RouteGroup.Prefix}/stock/adjustments", adjustment)
                    : Results.Accepted($"{V1RouteGroup.Prefix}/stock/adjustments", adjustment);
            })
            .WithName("createStockAdjustment")
            .RequirePermission(ModuleCatalogue.Stock, PermissionAction.Edit)
            .WithValidation<StockAdjustmentRequest>()
            .WithPostingIdempotency()
            .Produces<StockAdjustmentDto>(StatusCodes.Status201Created)
            .Produces<StockAdjustmentDto>(StatusCodes.Status202Accepted)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict)
            .Produces(StatusCodes.Status422UnprocessableEntity);

        // The Company Admin, also through a Super Admin's 'login as' (recorded with the impersonation flag, SEC-BE-020); never staff.
        var approvals = app.MapV1().WithTags("Stock").RequireCompanySetup();

        approvals.MapGet("approvals", async (int? page, int? pageSize, string? status, ApprovalService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.ListAsync(page, pageSize, status, cancellationToken)))
            .WithName("listApprovals")
            .Produces<ApprovalPageDto>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        approvals.MapPost("approvals/{approvalId:guid}/approve", async (Guid approvalId, ApprovalDecision decision, ApprovalService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.ApproveAsync(approvalId, decision, cancellationToken)))
            .WithName("approveRequest")
            .WithValidation<ApprovalDecision>()
            .WithPostingIdempotency()
            .Produces<ApprovalRequestDto>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict)
            .Produces(StatusCodes.Status422UnprocessableEntity);

        approvals.MapPost("approvals/{approvalId:guid}/reject", async (Guid approvalId, ApprovalDecision decision, ApprovalService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.RejectAsync(approvalId, decision, cancellationToken)))
            .WithName("rejectRequest")
            .WithValidation<ApprovalDecision>()
            .Produces<ApprovalRequestDto>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict);

        return app;
    }
}
