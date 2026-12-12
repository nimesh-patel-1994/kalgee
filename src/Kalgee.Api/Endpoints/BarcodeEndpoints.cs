using Kalgee.Api.Authorization;
using Kalgee.Api.Filters;
using Kalgee.Api.Startup;
using Kalgee.Application.Barcodes;
using Kalgee.Domain.Access;

namespace Kalgee.Api.Endpoints;

/// <summary>Barcode images and label sheets of products (TS-019 steps 6 and 7).</summary>
public static class BarcodeEndpoints
{
    public static IEndpointRouteBuilder MapBarcodes(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        var v1 = app.MapV1().WithTags("Alerts and barcodes");

        v1.MapGet("products/{productId:guid}/barcode", async (
                Guid productId, string? symbology, string? format, int? scale, BarcodeService service, HttpResponse response, CancellationToken cancellationToken) =>
            {
                var image = await service.GetAsync(productId, symbology, format, scale, cancellationToken);
                response.Headers.CacheControl = "private, max-age=300";
                return Results.Bytes(image.Content, image.ContentType);
            })
            .WithName("getProductBarcode")
            .RequirePermission(ModuleCatalogue.Products, PermissionAction.View)
            .Produces<Stream>(StatusCodes.Status200OK, "image/png", "image/svg+xml")
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status422UnprocessableEntity);

        v1.MapPost("barcode-labels/pdf", async (BarcodeLabelRequest request, LabelSheetService service, CancellationToken cancellationToken) =>
            {
                var sheet = await service.PrintAsync(request, cancellationToken);
                return Results.Bytes(sheet.Content, "application/pdf", sheet.FileName);
            })
            .WithName("printBarcodeLabels")
            .WithMetadata(RequestTimeouts.LongRunningEndpoint)
            .RequirePermission(ModuleCatalogue.Products, PermissionAction.View)
            .WithValidation<BarcodeLabelRequest>()
            .Produces<Stream>(StatusCodes.Status200OK, "application/pdf")
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status422UnprocessableEntity);

        return app;
    }
}
