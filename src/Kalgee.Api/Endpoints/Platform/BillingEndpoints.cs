using Kalgee.Api.Authorization;
using Kalgee.Api.Filters;
using Kalgee.Api.Startup;
using Kalgee.Application.Billing;
using Kalgee.Application.Common.Paging;

namespace Kalgee.Api.Endpoints.Platform;

/// <summary>Platform settings and the subscription invoices of all companies (TS-010). Super Admin only; impersonation tokens are refused.</summary>
public static class BillingEndpoints
{
    public static IEndpointRouteBuilder MapPlatformBilling(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        var settings = app.MapV1().MapGroup("/platform/settings").WithTags("Platform administration").RequireSuperAdmin();

        settings.MapGet(string.Empty, async (PlatformSettingsService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.GetAsync(cancellationToken)))
            .WithName("getPlatformSettings")
            .Produces<PlatformSettingsDto>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        settings.MapPut(string.Empty, async (PlatformSettingsUpdateRequest request, PlatformSettingsService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.UpdateAsync(request, cancellationToken)))
            .WithName("updatePlatformSettings")
            .WithValidation<PlatformSettingsUpdateRequest>()
            .Produces<PlatformSettingsDto>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status409Conflict)
            .Produces(StatusCodes.Status422UnprocessableEntity);

        var invoices = app.MapV1().MapGroup("/platform/subscription-invoices").WithTags("Subscription billing").RequireSuperAdmin();

        invoices.MapGet(string.Empty, async (int? page, int? pageSize, string? q, Guid? companyId, string? status, InvoiceService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.ListAsync(new InvoiceListQuery(page, pageSize, q, companyId, status), cancellationToken)))
            .WithName("listSubscriptionInvoices")
            .Produces<PageResult<SubscriptionInvoiceDto>>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        invoices.MapPost(string.Empty, async (IssueInvoiceRequest request, InvoiceService service, CancellationToken cancellationToken) =>
            {
                var invoice = await service.IssueAsync(request, cancellationToken);
                return Results.Created($"{V1RouteGroup.Prefix}/platform/subscription-invoices/{invoice.Id}", invoice);
            })
            .WithName("issueSubscriptionInvoice")
            .WithValidation<IssueInvoiceRequest>()
            .WithIdempotency()
            .Produces<SubscriptionInvoiceDto>(StatusCodes.Status201Created)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict)
            .Produces(StatusCodes.Status422UnprocessableEntity);

        invoices.MapGet("{invoiceId:guid}", async (Guid invoiceId, InvoiceService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.GetAsync(invoiceId, cancellationToken)))
            .WithName("getSubscriptionInvoice")
            .Produces<SubscriptionInvoiceDto>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound);

        invoices.MapGet("{invoiceId:guid}/pdf", async (Guid invoiceId, InvoiceService service, CancellationToken cancellationToken) =>
            {
                var file = await service.GetPdfAsync(invoiceId, cancellationToken);
                return Results.File(file.Content, "application/pdf", file.FileName);
            })
            .WithName("downloadSubscriptionInvoicePdf")
            .WithMetadata(RequestTimeouts.LongRunningEndpoint)
            .Produces<Stream>(StatusCodes.Status200OK, "application/pdf")
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound);

        invoices.MapPost("{invoiceId:guid}/payments", async (Guid invoiceId, ManualPaymentRequest request, PaymentService service, CancellationToken cancellationToken) =>
                Results.Json(await service.RecordManualAsync(invoiceId, request, cancellationToken), statusCode: StatusCodes.Status201Created))
            .WithName("recordManualPayment")
            .WithValidation<ManualPaymentRequest>()
            .WithIdempotency(required: true)
            .Produces<SubscriptionPaymentDto>(StatusCodes.Status201Created)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict)
            .Produces(StatusCodes.Status422UnprocessableEntity);

        app.MapV1().MapGroup("/platform/companies/{companyId:guid}/payments").WithTags("Subscription billing").RequireSuperAdmin()
            .MapGet(string.Empty, async (Guid companyId, int? page, int? pageSize, PaymentService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.ListAsync(companyId, page, pageSize, cancellationToken)))
            .WithName("listCompanyPayments")
            .Produces<PageResult<SubscriptionPaymentDto>>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound);

        return app;
    }
}
