using Kalgee.Api.Authorization;
using Kalgee.Api.Filters;
using Kalgee.Api.Startup;
using Kalgee.Application.Common.Paging;
using Kalgee.Application.Purchasing;
using Kalgee.Domain.Access;

namespace Kalgee.Api.Endpoints;

/// <summary>Purchase bills, their attached file, the prefill from a goods receipt (TS-027) and the printable PDF (TS-028).</summary>
public static class PurchaseBillEndpoints
{
    public static IEndpointRouteBuilder MapPurchaseBills(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        var v1 = app.MapV1().WithTags("Purchasing");

        v1.MapGet("goods-receipts/{goodsReceiptId:guid}/bill-draft", async (Guid goodsReceiptId, PurchaseBillQueryService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.DraftAsync(goodsReceiptId, cancellationToken)))
            .WithName("getGoodsReceiptBillDraft")
            .RequirePermission(ModuleCatalogue.PurchaseBills, PermissionAction.Create)
            .Produces<PurchaseBillDraftDto>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound);

        v1.MapGet("purchase-bills", async (
                int? page, int? pageSize, string? q, Guid? supplierId, string? status, DateOnly? fromDate, DateOnly? toDate,
                PurchaseBillQueryService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.ListAsync(new PurchaseBillQuery(page, pageSize, q, supplierId, status, fromDate, toDate), cancellationToken)))
            .WithName("listPurchaseBills")
            .RequirePermission(ModuleCatalogue.PurchaseBills, PermissionAction.View)
            .Produces<PageResult<PurchaseBillSummaryDto>>()
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        v1.MapPost("purchase-bills", async (PurchaseBillRequest request, PurchaseBillService service, CancellationToken cancellationToken) =>
            {
                var bill = await service.CreateAsync(request, cancellationToken);
                return Results.Created($"{V1RouteGroup.Prefix}/purchase-bills/{bill.Id}", bill);
            })
            .WithName("createPurchaseBill")
            .RequirePermission(ModuleCatalogue.PurchaseBills, PermissionAction.Create)
            .WithValidation<PurchaseBillRequest>()
            .WithPostingIdempotency()
            .Produces<PurchaseBillDto>(StatusCodes.Status201Created)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict)
            .Produces(StatusCodes.Status422UnprocessableEntity);

        v1.MapGet("purchase-bills/{purchaseBillId:guid}", async (Guid purchaseBillId, PurchaseBillQueryService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.GetAsync(purchaseBillId, cancellationToken)))
            .WithName("getPurchaseBill")
            .RequirePermission(ModuleCatalogue.PurchaseBills, PermissionAction.View)
            .Produces<PurchaseBillDto>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound);

        v1.MapPut("purchase-bills/{purchaseBillId:guid}/attachment", async (Guid purchaseBillId, BillAttachmentRequest request, PurchaseBillService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.SetAttachmentAsync(purchaseBillId, request, cancellationToken)))
            .WithName("setPurchaseBillAttachment")
            .RequirePermission(ModuleCatalogue.PurchaseBills, PermissionAction.Create)
            .WithValidation<BillAttachmentRequest>()
            .Produces<PurchaseBillDto>()
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict);

        v1.MapGet("purchase-bills/{purchaseBillId:guid}/pdf", async (Guid purchaseBillId, PurchaseBillPdfService service, CancellationToken cancellationToken) =>
            {
                var file = await service.GetAsync(purchaseBillId, cancellationToken);
                return Results.File(file.Content, "application/pdf", file.FileName);
            })
            .WithName("getPurchaseBillPdf")
            .RequirePermission(ModuleCatalogue.PurchaseBills, PermissionAction.View)
            .WithMetadata(RequestTimeouts.LongRunningEndpoint)
            .Produces<Stream>(StatusCodes.Status200OK, "application/pdf")
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound);

        return app;
    }
}
