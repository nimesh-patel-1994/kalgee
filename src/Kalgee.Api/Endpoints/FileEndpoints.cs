using System.Text.Json.Serialization;

using Kalgee.Api.Filters;
using Kalgee.Api.Middleware;
using Kalgee.Application.Common.Errors;
using Kalgee.Application.Files;

using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Net.Http.Headers;

namespace Kalgee.Api.Endpoints;

/// <summary>Upload and download of files (TS-003 step 10).</summary>
public static class FileEndpoints
{
    /// <summary>Room for the multipart boundaries and headers around the file.</summary>
    private const int MultipartOverhead = 16 * 1024;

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
            .Accepts<UploadFileForm>("multipart/form-data")
            .WithMetadata(new UploadSizeLimit(), new BufferedBodyLimit(FileService.MaxImageBytes + MultipartOverhead, FileService.MaxImageBytes))
            .WithIdempotency()
            .Produces<FileRefDto>(StatusCodes.Status201Created)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status413PayloadTooLarge)
            .Produces(StatusCodes.Status415UnsupportedMediaType);

        files.MapGet("{fileId:guid}", async (Guid fileId, FileService service, HttpResponse response, CancellationToken cancellationToken) =>
            {
                var file = await service.OpenAsync(fileId, cancellationToken);
                // Every PH-1 file is an image, so it may be shown in the page; nosniff is set for all responses.
                var disposition = new ContentDispositionHeaderValue("inline");
                disposition.SetHttpFileName(file.FileName);
                response.Headers.ContentDisposition = disposition.ToString();
                return Results.Stream(file.Content, file.ContentType);
            })
            .WithName("getFile")
            .Produces<Stream>(StatusCodes.Status200OK, "application/octet-stream")
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status404NotFound);

        return app;
    }

    private static async Task<(string Purpose, string FileName, byte[] Content)> ReadFormAsync(HttpRequest request, CancellationToken cancellationToken)
    {
        if (request.ContentLength > FileService.MaxImageBytes + MultipartOverhead)
        {
            throw new PayloadTooLargeException(FileService.MaxImageBytes);
        }

        var boundary = MediaTypeHeaderValue.TryParse(request.ContentType, out var type) ? HeaderUtilities.RemoveQuotes(type.Boundary).Value : null;
        if (string.IsNullOrEmpty(boundary) || boundary.Length > 70)
        {
            throw new ValidationFailedException("file", "Send the file as multipart/form-data.");
        }

        string? purpose = null;
        string? fileName = null;
        byte[]? content = null;
        try
        {
            var reader = new MultipartReader(boundary, request.Body);
            while (await reader.ReadNextSectionAsync(cancellationToken) is { } section)
            {
                if (!ContentDispositionHeaderValue.TryParse(section.ContentDisposition, out var disposition))
                {
                    continue;
                }

                var field = HeaderUtilities.RemoveQuotes(disposition.Name).Value;
                if (field == "purpose" && purpose is null)
                {
                    var buffer = new char[64];
                    using var text = new StreamReader(section.Body);
                    purpose = new string(buffer, 0, await text.ReadBlockAsync(buffer, cancellationToken));
                }
                else if (field == "file" && content is null)
                {
                    fileName = disposition.FileNameStar.HasValue ? disposition.FileNameStar.Value : HeaderUtilities.RemoveQuotes(disposition.FileName).Value;
                    content = await FileService.ReadWithinLimitAsync(section.Body, cancellationToken);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException && ex is not BadHttpRequestException)
        {
            throw new ValidationFailedException("file", "The multipart body could not be read.");
        }

        if (content is null)
        {
            throw new ValidationFailedException("file", "A file is required.");
        }

        return purpose is null
            ? throw new ValidationFailedException("purpose", "purpose is required.")
            : (purpose, fileName ?? string.Empty, content);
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
}

/// <summary>The multipart body of <c>uploadFile</c>, for the OpenAPI document only: the endpoint reads it itself.</summary>
public sealed record UploadFileForm
{
    public required IFormFile File { get; init; }

    public required UploadPurpose Purpose { get; init; }
}
