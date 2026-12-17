using Kalgee.Api.Authorization;
using Kalgee.Api.Filters;
using Kalgee.Application.Common.Paging;
using Kalgee.Application.Sales;
using Kalgee.Domain.Access;

namespace Kalgee.Api.Endpoints;

/// <summary>Sellable products and sales invoices: preview, issue, reads and cancel (TS-030).</summary>
public static class SalesEndpoints
{
    public static IEndpointRouteBuilder MapSales(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        var v1 = app.MapV1().WithTags("Sales");

        v1.MapGet("sales/products", async (int? page, int? pageSize, string? q, SellableProductQueryService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.ListAsync(new SellableProductQuery(page, pageSize, q), cancellationToken)))
            .WithName("listSellableProducts")
            .RequirePermission(ModuleCatalogue.SalesInvoices, PermissionAction.Create)
            .Produces<PageResult<SellableProductDto>>()
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        v1.MapGet("sales/products/{itemId:guid}/batches", async (
                Guid itemId, int? page, int? pageSize, SellableProductQueryService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.ListBatchesAsync(itemId, page, pageSize, cancellationToken)))
            .WithName("listSellableBatches")
            .RequirePermission(ModuleCatalogue.SalesInvoices, PermissionAction.Create)
            .Produces<PageResult<SellableBatchDto>>()
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound);

        v1.MapPost("sales-invoices/preview", async (SalesInvoiceRequest request, SalesInvoiceService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.PreviewAsync(request, cancellationToken)))
            .WithName("previewSalesInvoice")
            .RequirePermission(ModuleCatalogue.SalesInvoices, PermissionAction.Create)
            .WithValidation<SalesInvoiceRequest>()
            .Produces<SalesInvoicePreviewDto>()
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status422UnprocessableEntity);

        v1.MapGet("sales-invoices", async (
                int? page, int? pageSize, string? q, Guid? customerId, string? billType, string? invoiceType, string? status,
                DateOnly? fromDate, DateOnly? toDate, string? sort, SalesInvoiceQueryService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.ListAsync(
                    new SalesInvoiceQuery(page, pageSize, q, customerId, billType, invoiceType, status, fromDate, toDate, sort), cancellationToken)))
            .WithName("listSalesInvoices")
            .RequirePermission(ModuleCatalogue.SalesInvoices, PermissionAction.View)
            .Produces<PageResult<SalesInvoiceSummaryDto>>()
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        v1.MapPost("sales-invoices", async (SalesInvoiceRequest request, SalesInvoiceService service, CancellationToken cancellationToken) =>
            {
                var invoice = await service.CreateAsync(request, cancellationToken);
                return Results.Created($"{V1RouteGroup.Prefix}/sales-invoices/{invoice.Id}", invoice);
            })
            .WithName("createSalesInvoice")
            .RequirePermission(ModuleCatalogue.SalesInvoices, PermissionAction.Create)
            .WithValidation<SalesInvoiceRequest>()
            .WithPostingIdempotency()
            .Produces<SalesInvoiceDto>(StatusCodes.Status201Created)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict)
            .Produces(StatusCodes.Status422UnprocessableEntity);

        v1.MapGet("sales-invoices/{salesInvoiceId:guid}", async (Guid salesInvoiceId, SalesInvoiceQueryService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.GetAsync(salesInvoiceId, cancellationToken)))
            .WithName("getSalesInvoice")
            .RequirePermission(ModuleCatalogue.SalesInvoices, PermissionAction.View)
            .Produces<SalesInvoiceDto>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound);

        v1.MapPost("sales-invoices/{salesInvoiceId:guid}/cancel", async (
                Guid salesInvoiceId, CancelSalesInvoiceRequest request, SalesInvoiceService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.CancelAsync(salesInvoiceId, request, cancellationToken)))
            .WithName("cancelSalesInvoice")
            .RequirePermission(ModuleCatalogue.SalesInvoices, PermissionAction.Edit)
            .WithValidation<CancelSalesInvoiceRequest>()
            .WithPostingIdempotency()
            .Produces<SalesInvoiceDto>()
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict)
            .Produces(StatusCodes.Status422UnprocessableEntity);

        return app;
    }
}
