using Kalgee.Api.Authorization;
using Kalgee.Api.Filters;
using Kalgee.Api.Startup;
using Kalgee.Application.Billing;
using Kalgee.Application.Common.Paging;

namespace Kalgee.Api.Endpoints;

/// <summary>The company's own subscription invoices and their online payment (TS-010, TS-022). Company Admin only.</summary>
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
            .WithMetadata(RequestTimeouts.LongRunningEndpoint)
            .Produces<Stream>(StatusCodes.Status200OK, "application/pdf")
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound);

        invoices.MapPost("{invoiceId:guid}/razorpay-order", async (Guid invoiceId, RazorpayOrderService service, CancellationToken cancellationToken) =>
                Results.Json(await service.CreateAsync(invoiceId, cancellationToken), statusCode: StatusCodes.Status201Created))
            .WithName("createSubscriptionRazorpayOrder")
            .WithIdempotency(required: true)
            .Produces<RazorpayOrderDto>(StatusCodes.Status201Created)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict)
            .Produces(StatusCodes.Status422UnprocessableEntity)
            .Produces(StatusCodes.Status502BadGateway);

        return app;
    }
}
