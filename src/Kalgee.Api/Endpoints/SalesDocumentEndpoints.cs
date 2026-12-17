using Kalgee.Api.Authorization;
using Kalgee.Api.Filters;
using Kalgee.Api.Startup;
using Kalgee.Application.Common.Paging;
using Kalgee.Application.Sales;
using Kalgee.Domain.Access;

namespace Kalgee.Api.Endpoints;

/// <summary>The invoice PDF, its share links and its email (TS-031).</summary>
public static class SalesDocumentEndpoints
{
    public static IEndpointRouteBuilder MapSalesDocuments(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        var invoice = app.MapV1().MapGroup("sales-invoices/{salesInvoiceId:guid}").WithTags("Sales");

        invoice.MapGet("pdf", async (Guid salesInvoiceId, string? format, HttpContext http, SalesInvoiceDocumentService service, CancellationToken cancellationToken) =>
            {
                var file = await service.GetPdfAsync(salesInvoiceId, SalesInvoiceDocumentService.ParseFormat(format), cancellationToken);
                http.Response.Headers.CacheControl = "no-store";
                return Results.File(file.Content, "application/pdf", file.FileName);
            })
            .WithName("getSalesInvoicePdf")
            .RequirePermission(ModuleCatalogue.SalesInvoices, PermissionAction.View)
            .WithMetadata(RequestTimeouts.LongRunningEndpoint)
            .Produces<Stream>(StatusCodes.Status200OK, "application/pdf")
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound);

        invoice.MapGet("share-links", async (Guid salesInvoiceId, int? page, int? pageSize, InvoiceShareService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.ListAsync(salesInvoiceId, page, pageSize, cancellationToken)))
            .WithName("listInvoiceShareLinks")
            .RequirePermission(ModuleCatalogue.SalesInvoices, PermissionAction.View)
            .Produces<PageResult<InvoiceShareLinkDto>>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound);

        // The answer holds the token, so it is never stored (SEC-BE-028); the key also names the link for the service.
        invoice.MapPost("share-links", async (
                Guid salesInvoiceId, InvoiceShareLinkCreate request, HttpContext http, InvoiceShareService service, CancellationToken cancellationToken) =>
            {
                // The filter has refused a key that is not a UUID.
                Guid? key = http.Request.Headers.TryGetValue(IdempotencyFilter.HeaderName, out var header) ? Guid.Parse(header.ToString()) : null;

                var link = await service.CreateAsync(salesInvoiceId, request, key, cancellationToken);
                http.Response.Headers.CacheControl = "no-store";
                return Results.Json(link, statusCode: StatusCodes.Status201Created);
            })
            .WithName("createInvoiceShareLink")
            .RequirePermission(ModuleCatalogue.SalesInvoices, PermissionAction.Create)
            .WithValidation<InvoiceShareLinkCreate>()
            .WithIdempotencyWithoutStoredBody()
            .Produces<InvoiceShareLinkCreatedDto>(StatusCodes.Status201Created)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound);

        invoice.MapDelete("share-links/{shareLinkId:guid}", async (Guid salesInvoiceId, Guid shareLinkId, InvoiceShareService service, CancellationToken cancellationToken) =>
            {
                await service.RevokeAsync(salesInvoiceId, shareLinkId, cancellationToken);
                return Results.NoContent();
            })
            .WithName("revokeInvoiceShareLink")
            .RequirePermission(ModuleCatalogue.SalesInvoices, PermissionAction.Create)
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound);

        invoice.MapPost("email", async (Guid salesInvoiceId, InvoiceEmailRequest request, InvoiceShareService service, CancellationToken cancellationToken) =>
                Results.Json(await service.EmailAsync(salesInvoiceId, request, cancellationToken), statusCode: StatusCodes.Status202Accepted))
            .WithName("emailSalesInvoice")
            .RequirePermission(ModuleCatalogue.SalesInvoices, PermissionAction.Create)
            .WithValidation<InvoiceEmailRequest>()
            .WithIdempotency(required: true)
            .Produces<InvoiceEmailResultDto>(StatusCodes.Status202Accepted)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict)
            .Produces(StatusCodes.Status429TooManyRequests);

        return app;
    }
}
