using Kalgee.Api.Authorization;
using Kalgee.Api.Filters;
using Kalgee.Api.Startup;
using Kalgee.Application.Common.Paging;
using Kalgee.Application.Sales;
using Kalgee.Domain.Access;

namespace Kalgee.Api.Endpoints;

/// <summary>Credit notes (sales returns), delivery challans and the B2B/B2C sales tax summary (TS-033).</summary>
public static class SalesReturnEndpoints
{
    public static IEndpointRouteBuilder MapSalesReturns(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        var v1 = app.MapV1().WithTags("Sales");

        v1.MapGet("credit-notes", async (
                int? page, int? pageSize, Guid? customerId, Guid? salesInvoiceId, string? invoiceType, CreditNoteQueryService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.ListAsync(new CreditNoteQuery(page, pageSize, customerId, salesInvoiceId, invoiceType), cancellationToken)))
            .WithName("listCreditNotes")
            .RequirePermission(ModuleCatalogue.SalesReturns, PermissionAction.View)
            .Produces<PageResult<CreditNoteDto>>()
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        v1.MapPost("credit-notes", async (CreditNoteRequest request, CreditNoteService service, CancellationToken cancellationToken) =>
            {
                var note = await service.CreateAsync(request, cancellationToken);
                return Results.Created($"{V1RouteGroup.Prefix}/credit-notes/{note.Id}", note);
            })
            .WithName("createCreditNote")
            .RequirePermission(ModuleCatalogue.SalesReturns, PermissionAction.Create)
            .WithValidation<CreditNoteRequest>()
            .WithPostingIdempotency()
            .Produces<CreditNoteDto>(StatusCodes.Status201Created)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict)
            .Produces(StatusCodes.Status422UnprocessableEntity);

        v1.MapGet("credit-notes/{creditNoteId:guid}", async (Guid creditNoteId, CreditNoteQueryService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.GetAsync(creditNoteId, cancellationToken)))
            .WithName("getCreditNote")
            .RequirePermission(ModuleCatalogue.SalesReturns, PermissionAction.View)
            .Produces<CreditNoteDto>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound);

        v1.MapGet("credit-notes/{creditNoteId:guid}/pdf", async (
                Guid creditNoteId, string? format, HttpContext http, SalesInvoiceDocumentService service, CancellationToken cancellationToken) =>
            {
                var file = await service.GetCreditNotePdfAsync(creditNoteId, SalesInvoiceDocumentService.ParseFormat(format), cancellationToken);
                http.Response.Headers.CacheControl = "no-store";
                return Results.File(file.Content, "application/pdf", file.FileName);
            })
            .WithName("getCreditNotePdf")
            .RequirePermission(ModuleCatalogue.SalesReturns, PermissionAction.View)
            .WithMetadata(RequestTimeouts.LongRunningEndpoint)
            .Produces<Stream>(StatusCodes.Status200OK, "application/pdf")
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound);

        v1.MapGet("delivery-challans", async (
                int? page, int? pageSize, string? q, string? status, string? purpose, DeliveryChallanQueryService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.ListAsync(new DeliveryChallanQuery(page, pageSize, q, status, purpose), cancellationToken)))
            .WithName("listDeliveryChallans")
            .RequirePermission(ModuleCatalogue.DeliveryChallans, PermissionAction.View)
            .Produces<PageResult<DeliveryChallanDto>>()
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        v1.MapPost("delivery-challans", async (DeliveryChallanRequest request, DeliveryChallanService service, CancellationToken cancellationToken) =>
            {
                var challan = await service.CreateAsync(request, cancellationToken);
                return Results.Created($"{V1RouteGroup.Prefix}/delivery-challans/{challan.Id}", challan);
            })
            .WithName("createDeliveryChallan")
            .RequirePermission(ModuleCatalogue.DeliveryChallans, PermissionAction.Create)
            .WithValidation<DeliveryChallanRequest>()
            .WithPostingIdempotency()
            .Produces<DeliveryChallanDto>(StatusCodes.Status201Created)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict)
            .Produces(StatusCodes.Status422UnprocessableEntity);

        v1.MapGet("delivery-challans/{deliveryChallanId:guid}", async (Guid deliveryChallanId, DeliveryChallanQueryService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.GetAsync(deliveryChallanId, cancellationToken)))
            .WithName("getDeliveryChallan")
            .RequirePermission(ModuleCatalogue.DeliveryChallans, PermissionAction.View)
            .Produces<DeliveryChallanDto>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound);

        v1.MapPost("delivery-challans/{deliveryChallanId:guid}/returns", async (
                Guid deliveryChallanId, ChallanReturnRequest request, DeliveryChallanService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.ReturnStockAsync(deliveryChallanId, request, cancellationToken)))
            .WithName("returnDeliveryChallanStock")
            .RequirePermission(ModuleCatalogue.DeliveryChallans, PermissionAction.Edit)
            .WithValidation<ChallanReturnRequest>()
            .WithPostingIdempotency()
            .Produces<DeliveryChallanDto>()
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict)
            .Produces(StatusCodes.Status422UnprocessableEntity);

        v1.MapGet("delivery-challans/{deliveryChallanId:guid}/pdf", async (
                Guid deliveryChallanId, string? format, HttpContext http, SalesInvoiceDocumentService service, CancellationToken cancellationToken) =>
            {
                var file = await service.GetChallanPdfAsync(deliveryChallanId, SalesInvoiceDocumentService.ParseFormat(format), cancellationToken);
                http.Response.Headers.CacheControl = "no-store";
                return Results.File(file.Content, "application/pdf", file.FileName);
            })
            .WithName("getDeliveryChallanPdf")
            .RequirePermission(ModuleCatalogue.DeliveryChallans, PermissionAction.View)
            .WithMetadata(RequestTimeouts.LongRunningEndpoint)
            .Produces<Stream>(StatusCodes.Status200OK, "application/pdf")
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound);

        v1.MapGet("sales/tax-summary", async (DateOnly? fromDate, DateOnly? toDate, SalesTaxSummaryService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.GetAsync(fromDate, toDate, cancellationToken)))
            .WithName("getSalesTaxSummary")
            .RequirePermission(ModuleCatalogue.SalesInvoices, PermissionAction.View)
            .Produces<SalesTaxSummaryDto>()
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        return app;
    }
}
