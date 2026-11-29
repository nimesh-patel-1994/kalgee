using Kalgee.Api.Authorization;
using Kalgee.Application.Billing;
using Kalgee.Application.Common.Paging;

namespace Kalgee.Api.Endpoints;

/// <summary>The company's own subscription invoices (TS-010). Company Admin only.</summary>
public static class CompanyBillingEndpoints
{
    public static IEndpointRouteBuilder MapCompanyBilling(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        var invoices = app.MapV1().MapGroup("/company/subscription/invoices").WithTags("Subscription billing").RequireCompanyAdmin();

        invoices.MapGet(string.Empty, async (int? page, int? pageSize, InvoiceService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.ListOwnAsync(page, pageSize, cancellationToken)))
            .WithName("listMySubscriptionInvoices")
            .Produces<PageResult<SubscriptionInvoiceDto>>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        invoices.MapGet("{invoiceId:guid}/pdf", async (Guid invoiceId, InvoiceService service, CancellationToken cancellationToken) =>
            {
                var file = await service.GetOwnPdfAsync(invoiceId, cancellationToken);
                return Results.File(file.Content, "application/pdf", file.FileName);
            })
            .WithName("downloadMySubscriptionInvoicePdf")
            .Produces<Stream>(StatusCodes.Status200OK, "application/pdf")
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound);

        return app;
    }
}
