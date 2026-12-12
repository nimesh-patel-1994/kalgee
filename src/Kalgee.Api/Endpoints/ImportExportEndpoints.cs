using Kalgee.Api.Authorization;
using Kalgee.Api.Filters;
using Kalgee.Api.Middleware;
using Kalgee.Api.Startup;
using Kalgee.Application.Common.Paging;
using Kalgee.Application.Imports;
using Kalgee.Application.Staff;

using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.Net.Http.Headers;

namespace Kalgee.Api.Endpoints;

/// <summary>Import and export of the masters (TS-015). The module of the permission is the entity (SEC-BE-018).</summary>
public static class ImportExportEndpoints
{
    private const string EntityNamesNoRecord = "The entity in the route names a master, not a record: the data read or written is the caller's own.";

    public static IEndpointRouteBuilder MapImportExport(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        var v1 = app.MapV1().WithTags("Import and export");

        v1.MapGet("imports/{entity}/template", (string entity, string? format, ImportService service, HttpResponse response) =>
                Download(response, service.Template(entity, format)))
            .WithName("downloadImportTemplate")
            .RequireAuthorization(EntityPermissionRequirement.CreatePolicy)
            .WithMetadata(new CrossTenantExemptAttribute(EntityNamesNoRecord))
            .Produces<Stream>(StatusCodes.Status200OK, ImportFormats.ContentType(Domain.Importing.ImportFormat.Xlsx), "text/csv")
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound);

        v1.MapPost("imports/{entity}", async (string entity, HttpRequest request, ImportService service, CancellationToken cancellationToken) =>
            {
                var form = await MultipartUpload.ReadAsync(request, ImportLimits.MaxFileBytes, null, cancellationToken);
                var job = await service.UploadAsync(entity, form.FileName, form.Content, cancellationToken);
                return Results.Created($"{V1RouteGroup.Prefix}/import-jobs/{job.Id}", job);
            })
            .WithName("uploadImport")
            .WithMetadata(RequestTimeouts.LongRunningEndpoint)
            .RequireAuthorization(EntityPermissionRequirement.CreatePolicy)
            .WithMetadata(new CrossTenantExemptAttribute(EntityNamesNoRecord))
            .Accepts<UploadImportForm>("multipart/form-data")
            .WithMetadata(new ImportSizeLimit(), new BufferedBodyLimit(ImportLimits.MaxFileBytes + MultipartUpload.Overhead, ImportLimits.MaxFileBytes))
            .WithIdempotency()
            .Produces<ImportJobDto>(StatusCodes.Status201Created)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict)
            .Produces(StatusCodes.Status413PayloadTooLarge)
            .Produces(StatusCodes.Status415UnsupportedMediaType)
            .Produces(StatusCodes.Status422UnprocessableEntity);

        v1.MapGet("import-jobs/{jobId:guid}", async (Guid jobId, ImportService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.GetAsync(jobId, cancellationToken)))
            .WithName("getImportJob")
            .RequireAuthorization(EntityPermissionRequirement.CreatePolicy)
            .Produces<ImportJobDto>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound);

        v1.MapGet("import-jobs/{jobId:guid}/rows", async (Guid jobId, int? page, int? pageSize, string? status, ImportService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.ListRowsAsync(jobId, page, pageSize, status, cancellationToken)))
            .WithName("listImportRows")
            .RequireAuthorization(EntityPermissionRequirement.CreatePolicy)
            .Produces<PageResult<ImportRowDto>>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound);

        v1.MapPatch("import-jobs/{jobId:guid}/rows/{rowId:guid}", async (Guid jobId, Guid rowId, ImportRowFixRequest request, ImportService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.FixRowAsync(jobId, rowId, request, cancellationToken)))
            .WithName("fixImportRow")
            .RequireAuthorization(EntityPermissionRequirement.CreatePolicy)
            .WithValidation<ImportRowFixRequest>()
            .Produces<ImportRowDto>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict);

        v1.MapPost("import-jobs/{jobId:guid}/revalidate", async (Guid jobId, ImportService service, CancellationToken cancellationToken) =>
                Results.Json(await service.RevalidateAsync(jobId, cancellationToken), statusCode: StatusCodes.Status202Accepted))
            .WithName("revalidateImport")
            .RequireAuthorization(EntityPermissionRequirement.CreatePolicy)
            .Produces<ImportJobDto>(StatusCodes.Status202Accepted)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict);

        v1.MapPost("import-jobs/{jobId:guid}/confirm", async (Guid jobId, VersionOnlyRequest request, ImportService service, CancellationToken cancellationToken) =>
            {
                var (job, started) = await service.ConfirmAsync(jobId, request.Version, cancellationToken);
                return Results.Json(job, statusCode: started ? StatusCodes.Status202Accepted : StatusCodes.Status200OK);
            })
            .WithName("confirmImport")
            .RequireAuthorization(EntityPermissionRequirement.CreatePolicy)
            .WithValidation<VersionOnlyRequest>()
            .WithIdempotency(required: true)
            .Produces<ImportJobDto>(StatusCodes.Status200OK)
            .Produces<ImportJobDto>(StatusCodes.Status202Accepted)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict)
            .Produces(StatusCodes.Status422UnprocessableEntity);

        v1.MapGet("exports/{entity}", async (string entity, string? format, string? q, ExportService service, HttpResponse response, CancellationToken cancellationToken) =>
                Download(response, await service.ExportAsync(entity, format, q, cancellationToken)))
            .WithName("exportEntity")
            .WithMetadata(RequestTimeouts.LongRunningEndpoint)
            .RequireAuthorization(EntityPermissionRequirement.ExportPolicy)
            .WithMetadata(new CrossTenantExemptAttribute(EntityNamesNoRecord))
            .Produces<Stream>(StatusCodes.Status200OK, ImportFormats.ContentType(Domain.Importing.ImportFormat.Xlsx), "text/csv")
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status422UnprocessableEntity);

        return app;
    }

    private static IResult Download(HttpResponse response, SpreadsheetFile file)
    {
        // The name holds the entity and a date only.
        response.Headers.ContentDisposition = $"attachment; filename=\"{file.FileName}\"";
        response.Headers[HeaderNames.CacheControl] = "no-store";
        return Results.Bytes(file.Content, file.ContentType);
    }

    /// <summary>Larger bodies are cut off by the server; up to here the answer names the file limit.</summary>
    private sealed class ImportSizeLimit : IRequestSizeLimitMetadata
    {
        public long? MaxRequestBodySize => 2L * ImportLimits.MaxFileBytes;
    }
}

/// <summary>The multipart body of <c>uploadImport</c>, for the OpenAPI document only: the endpoint reads it itself.</summary>
public sealed record UploadImportForm
{
    public required IFormFile File { get; init; }
}
