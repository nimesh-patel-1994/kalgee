using Kalgee.Api.Authorization;
using Kalgee.Api.RateLimiting;
using Kalgee.Api.Startup;
using Kalgee.Application.Sales;

namespace Kalgee.Api.Endpoints;

/// <summary>The one route that opens a document without sign-in (TS-031 step 8, SEC-BE-028).</summary>
public static class SharedDocumentEndpoints
{
    public static IEndpointRouteBuilder MapSharedDocuments(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        var v1 = app.MapV1().WithTags("Sales");

        v1.MapGet("shared/invoices/{token}", async (string token, string? format, HttpContext http, SharedInvoiceService service, CancellationToken cancellationToken) =>
            {
                var file = await service.OpenAsync(token, format, cancellationToken);
                // The name is made of the invoice number only.
                http.Response.Headers.ContentDisposition = $"inline; filename=\"{file.FileName}\"";
                return Results.File(file.Content, "application/pdf");
            })
            .WithName("getSharedInvoice")
            .AllowAnonymous()
            .WithMetadata(new CrossTenantExemptAttribute("The token alone names the company and the invoice; there is no signed-in tenant."))
            .RequireRateLimiting(AuthRateLimits.SharedDocument)
            .WithMetadata(RequestTimeouts.LongRunningEndpoint)
            .Produces<Stream>(StatusCodes.Status200OK, "application/pdf")
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status429TooManyRequests);

        return app;
    }
}
