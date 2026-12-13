using Kalgee.Api.Authorization;
using Kalgee.Api.Filters;
using Kalgee.Application.Common.Paging;
using Kalgee.Application.Purchasing;
using Kalgee.Application.Staff;
using Kalgee.Application.Stock;
using Kalgee.Domain.Access;

namespace Kalgee.Api.Endpoints;

/// <summary>Purchase orders, their approval and the draft from a low-stock alert (TS-025).</summary>
public static class PurchaseOrderEndpoints
{
    public static IEndpointRouteBuilder MapPurchaseOrders(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        var v1 = app.MapV1().WithTags("Purchasing");

        v1.MapGet("purchase-orders", async (
                int? page, int? pageSize, string? q, string? status, string? approval, Guid? supplierId, string? sort,
                PurchaseOrderQueryService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.ListAsync(new PurchaseOrderQuery(page, pageSize, q, status, approval, supplierId, sort), cancellationToken)))
            .WithName("listPurchaseOrders")
            .RequirePermission(ModuleCatalogue.PurchaseOrders, PermissionAction.View)
            .Produces<PageResult<PurchaseOrderSummaryDto>>()
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        v1.MapPost("purchase-orders", async (PurchaseOrderRequest request, PurchaseOrderService service, CancellationToken cancellationToken) =>
            {
                var order = await service.CreateAsync(request, cancellationToken);
                return Results.Created($"{V1RouteGroup.Prefix}/purchase-orders/{order.Id}", order);
            })
            .WithName("createPurchaseOrder")
            .RequirePermission(ModuleCatalogue.PurchaseOrders, PermissionAction.Create)
            .WithValidation<PurchaseOrderRequest>()
            .WithPostingIdempotency(required: false)
            .Produces<PurchaseOrderDto>(StatusCodes.Status201Created)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict)
            .Produces(StatusCodes.Status422UnprocessableEntity);

        v1.MapGet("purchase-orders/{purchaseOrderId:guid}", async (Guid purchaseOrderId, PurchaseOrderQueryService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.GetAsync(purchaseOrderId, cancellationToken)))
            .WithName("getPurchaseOrder")
            .RequirePermission(ModuleCatalogue.PurchaseOrders, PermissionAction.View)
            .Produces<PurchaseOrderDto>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound);

        v1.MapPut("purchase-orders/{purchaseOrderId:guid}", async (Guid purchaseOrderId, PurchaseOrderUpdateRequest request, PurchaseOrderService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.UpdateAsync(purchaseOrderId, request, cancellationToken)))
            .WithName("updatePurchaseOrder")
            .RequirePermission(ModuleCatalogue.PurchaseOrders, PermissionAction.Edit)
            .WithValidation<PurchaseOrderUpdateRequest>()
            .Produces<PurchaseOrderDto>()
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict)
            .Produces(StatusCodes.Status422UnprocessableEntity);

        v1.MapPost("purchase-orders/{purchaseOrderId:guid}/submit", async (Guid purchaseOrderId, VersionOnlyRequest request, PurchaseOrderService service, CancellationToken cancellationToken) =>
            {
                var (order, status) = await service.SubmitAsync(purchaseOrderId, request, cancellationToken);
                return status == StatusCodes.Status200OK
                    ? Results.Ok(order)
                    : Results.Accepted($"{V1RouteGroup.Prefix}/purchase-orders/{order.Id}", order);
            })
            .WithName("submitPurchaseOrder")
            .RequirePermission(ModuleCatalogue.PurchaseOrders, PermissionAction.Edit)
            .WithValidation<VersionOnlyRequest>()
            .WithPostingIdempotency()
            .Produces<PurchaseOrderDto>()
            .Produces<PurchaseOrderDto>(StatusCodes.Status202Accepted)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict)
            .Produces(StatusCodes.Status422UnprocessableEntity);

        v1.MapPost("purchase-orders/{purchaseOrderId:guid}/cancel", async (Guid purchaseOrderId, VersionOnlyRequest request, PurchaseOrderService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.CancelAsync(purchaseOrderId, request, cancellationToken)))
            .WithName("cancelPurchaseOrder")
            .RequirePermission(ModuleCatalogue.PurchaseOrders, PermissionAction.Edit)
            .WithValidation<VersionOnlyRequest>()
            .Produces<PurchaseOrderDto>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict)
            .Produces(StatusCodes.Status422UnprocessableEntity);

        v1.MapPost("alerts/{alertId:guid}/purchase-order", async (Guid alertId, PurchaseOrderFromAlertRequest? request, PurchaseOrderService service, CancellationToken cancellationToken) =>
            {
                var (order, status) = await service.CreateFromAlertAsync(alertId, request, cancellationToken);
                return status == StatusCodes.Status201Created
                    ? Results.Created($"{V1RouteGroup.Prefix}/purchase-orders/{order.Id}", order)
                    : Results.Ok(order);
            })
            .WithName("createPurchaseOrderFromAlert")
            .RequirePermission(ModuleCatalogue.PurchaseOrders, PermissionAction.Create)
            .WithPostingIdempotency(required: false)
            .Produces<PurchaseOrderDto>()
            .Produces<PurchaseOrderDto>(StatusCodes.Status201Created)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status422UnprocessableEntity);

        // The Company Admin, also through 'login as' (SEC-BE-023); never staff.
        var approvals = app.MapV1().WithTags("Purchasing").RequireCompanySetup();

        approvals.MapPost("purchase-orders/{purchaseOrderId:guid}/approve", async (Guid purchaseOrderId, ApprovalDecision decision, PurchaseOrderService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.ApproveAsync(purchaseOrderId, decision, cancellationToken)))
            .WithName("approvePurchaseOrder")
            .WithValidation<ApprovalDecision>()
            .WithPostingIdempotency()
            .Produces<PurchaseOrderDto>()
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict);

        approvals.MapPost("purchase-orders/{purchaseOrderId:guid}/reject", async (Guid purchaseOrderId, ApprovalDecision decision, PurchaseOrderService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.RejectAsync(purchaseOrderId, decision, cancellationToken)))
            .WithName("rejectPurchaseOrder")
            .WithValidation<ApprovalDecision>()
            .Produces<PurchaseOrderDto>()
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict);

        return app;
    }
}
