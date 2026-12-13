using System.Text.Json.Serialization;

using Kalgee.Api.Filters;
using Kalgee.Api.Middleware;
using Kalgee.Api.RateLimiting;
using Kalgee.Api.Startup;
using Kalgee.Application.Common.Errors;
using Kalgee.Application.Files;

using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.Net.Http.Headers;

namespace Kalgee.Api.Endpoints;

/// <summary>Upload and download of files (TS-003 step 10).</summary>
public static class FileEndpoints
{
    public static IEndpointRouteBuilder MapFiles(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        var files = app.MapV1().MapGroup("/files").WithTags("Files").RequireAuthorization();

        // The form is read by hand, not bound: the size limit applies while the body is read (SEC-BE-013).
        // shortcut(BE-015): the idempotency hash covers the raw body, so a retry that builds a new multipart boundary under the same
        // key gets 422; upgrade (hash purpose and file content) when a client retries uploads, at the latest with PH-6.
        files.MapPost(string.Empty, async (HttpRequest request, FileService service, CancellationToken cancellationToken) =>
            {
                var (purpose, name, content) = await ReadFormAsync(request, cancellationToken);
                var file = await service.UploadAsync(purpose, name, content, cancellationToken);
                return Results.Created($"{V1RouteGroup.Prefix}/files/{file.Id}", file);
            })
            .WithName("uploadFile")
            .WithMetadata(RequestTimeouts.LongRunningEndpoint)
            .Accepts<UploadFileForm>("multipart/form-data")
            .WithMetadata(new UploadSizeLimit(), new BufferedBodyLimit(FileService.MaxPdfBytes + MultipartUpload.Overhead, FileService.MaxImageBytes))
            .AddEndpointFilter((context, next) => context.HttpContext.RequestServices.GetRequiredService<UploadRateLimiter>().InvokeAsync(context, next))
            .WithIdempotency()
            .Produces<FileRefDto>(StatusCodes.Status201Created)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status413PayloadTooLarge)
            .Produces(StatusCodes.Status415UnsupportedMediaType)
            .Produces(StatusCodes.Status422UnprocessableEntity)
            .Produces(StatusCodes.Status429TooManyRequests);

        files.MapGet("{fileId:guid}", async (Guid fileId, string? size, FileService service, HttpResponse response, CancellationToken cancellationToken) =>
            {
                var file = await service.OpenAsync(fileId, size, cancellationToken);
                // An image may be shown in the page; a PDF is only downloaded (SEC-BE-021). nosniff is set for all responses.
                var disposition = new ContentDispositionHeaderValue(file.ContentType == FileService.PdfContentType ? "attachment" : "inline");
                disposition.SetHttpFileName(file.FileName);
                response.Headers.ContentDisposition = disposition.ToString();
                return Results.Stream(file.Content, file.ContentType);
            })
            .WithName("getFile")
            .WithMetadata(RequestTimeouts.LongRunningEndpoint)
            .Produces<Stream>(StatusCodes.Status200OK, "application/octet-stream")
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status404NotFound);

        return app;
    }

    private static async Task<(string Purpose, string FileName, byte[] Content)> ReadFormAsync(HttpRequest request, CancellationToken cancellationToken)
    {
        // The purpose is known only once the body is read, so the largest limit applies here and the service applies the purpose's.
        // A file above it is reported with the image limit, as before label designs.
        var form = await MultipartUpload.ReadAsync(request, FileService.MaxPdfBytes, "purpose", cancellationToken);
        return form.Text is null
            ? throw new ValidationFailedException("purpose", "purpose is required.")
            : (form.Text, form.FileName, form.Content);
    }

    /// <summary>Larger bodies are cut off by the server; up to here the answer names the file limit.</summary>
    private sealed class UploadSizeLimit : IRequestSizeLimitMetadata
    {
        public long? MaxRequestBodySize => 4L * FileService.MaxImageBytes;
    }
}

/// <summary>Contract enum of the upload <c>purpose</c> (documentation of the multipart body).</summary>
public enum UploadPurpose
{
    [JsonStringEnumMemberName("avatar")]
    Avatar,

    [JsonStringEnumMemberName("company-logo")]
    CompanyLogo,

    [JsonStringEnumMemberName("product-image")]
    ProductImage,

    [JsonStringEnumMemberName("label-design")]
    LabelDesign,

    [JsonStringEnumMemberName("delivery-photo")]
    DeliveryPhoto,

    [JsonStringEnumMemberName("purchase-bill")]
    PurchaseBill,
}

/// <summary>The multipart body of <c>uploadFile</c>, for the OpenAPI document only: the endpoint reads it itself.</summary>
public sealed record UploadFileForm
{
    public required IFormFile File { get; init; }

    public required UploadPurpose Purpose { get; init; }
}
