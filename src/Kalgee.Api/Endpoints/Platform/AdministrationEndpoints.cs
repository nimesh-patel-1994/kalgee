using Kalgee.Api.Authorization;
using Kalgee.Api.Filters;
using Kalgee.Api.Startup;
using Kalgee.Application.Audit;
using Kalgee.Application.Common.Paging;
using Kalgee.Application.Platform;
using Kalgee.Application.Platform.Offboarding;
using Kalgee.Application.Reference;

namespace Kalgee.Api.Endpoints.Platform;

/// <summary>
/// Dashboard, reports, announcements, compliance profiles, global categories, the activity log and offboarding (TS-011). Super Admin only;
/// impersonation tokens are refused.
/// </summary>
public static class AdministrationEndpoints
{
    public static IEndpointRouteBuilder MapPlatformAdministration(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        var platform = app.MapV1().MapGroup("/platform").WithTags("Platform administration").RequireSuperAdmin();
        MapFigures(platform);
        MapAnnouncements(platform);
        MapCategories(platform);
        MapOffboarding(platform);

        platform.MapGet("audit-log", async (int? page, int? pageSize, DateTimeOffset? from, DateTimeOffset? to, Guid? companyId, Guid? actorUserId, AuditQueryService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.ListPlatformAsync(new PlatformAuditQuery(page, pageSize, from, to, companyId, actorUserId), cancellationToken)))
            .WithName("listPlatformAuditLog")
            .Produces<PageResult<AuditEntryDto>>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        return app;
    }

    private static void MapOffboarding(RouteGroupBuilder platform)
    {
        platform.MapPost("companies/{companyId:guid}/offboarding", async (Guid companyId, OffboardingStartRequest request, OffboardingService service, CancellationToken cancellationToken) =>
            {
                var offboarding = await service.StartAsync(companyId, request, cancellationToken);
                return Results.Created($"{V1RouteGroup.Prefix}/platform/offboarding-requests", offboarding);
            })
            .WithName("startOffboarding")
            .WithValidation<OffboardingStartRequest>()
            .WithIdempotency()
            .Produces<OffboardingRequestDto>(StatusCodes.Status201Created)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict)
            .Produces(StatusCodes.Status422UnprocessableEntity);

        var requests = platform.MapGroup("/offboarding-requests");

        requests.MapGet(string.Empty, async (int? page, int? pageSize, OffboardingService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.ListAsync(page, pageSize, cancellationToken)))
            .WithName("listOffboardingRequests")
            .Produces<PageResult<OffboardingRequestDto>>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        requests.MapGet("{requestId:guid}/export", async (Guid requestId, OffboardingService service, CancellationToken cancellationToken) =>
            {
                var export = await service.DownloadAsync(requestId, cancellationToken);
                return Results.File(export.Content, export.ContentType, export.FileName);
            })
            .WithName("downloadOffboardingExport")
            .WithMetadata(RequestTimeouts.LongRunningEndpoint)
            .Produces<Stream>(StatusCodes.Status200OK, "application/zip")
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status422UnprocessableEntity);

        requests.MapPost("{requestId:guid}/cancel", async (Guid requestId, OffboardingService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.CancelAsync(requestId, cancellationToken)))
            .WithName("cancelOffboarding")
            .Produces<OffboardingRequestDto>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status422UnprocessableEntity);
    }

    private static void MapFigures(RouteGroupBuilder platform)
    {
        platform.MapGet("dashboard", async (int? days, DateOnly? from, DateOnly? to, DashboardService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.GetAsync(new DashboardQuery(days, from, to), cancellationToken)))
            .WithName("getPlatformDashboard")
            .Produces<PlatformDashboardDto>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        platform.MapGet("reports/{report}", async (string report, DateOnly from, DateOnly to, ReportService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.GetAsync(report, from, to, cancellationToken)))
            .WithName("getPlatformReport")
            .WithMetadata(RequestTimeouts.LongRunningEndpoint)
            .WithMetadata(new CrossTenantExemptAttribute("The route parameter is the name of a report, not the id of a record."))
            .Produces<PlatformReportDto>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);
    }

    private static void MapAnnouncements(RouteGroupBuilder platform)
    {
        var announcements = platform.MapGroup("/announcements");

        announcements.MapGet(string.Empty, async (int? page, int? pageSize, AnnouncementService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.ListAsync(page, pageSize, cancellationToken)))
            .WithName("listAnnouncements")
            .Produces<PageResult<AnnouncementDto>>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        announcements.MapPost(string.Empty, async (AnnouncementWriteRequest request, AnnouncementService service, CancellationToken cancellationToken) =>
            {
                var announcement = await service.CreateAsync(request, cancellationToken);
                return Results.Created($"{V1RouteGroup.Prefix}/platform/announcements/{announcement.Id}", announcement);
            })
            .WithName("createAnnouncement")
            .WithValidation<AnnouncementWriteRequest>()
            .WithIdempotency()
            .Produces<AnnouncementDto>(StatusCodes.Status201Created)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status409Conflict)
            .Produces(StatusCodes.Status422UnprocessableEntity);

        announcements.MapPut("{announcementId:guid}", async (Guid announcementId, AnnouncementUpdateRequest request, AnnouncementService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.UpdateAsync(announcementId, request, cancellationToken)))
            .WithName("updateAnnouncement")
            .WithValidation<AnnouncementUpdateRequest>()
            .Produces<AnnouncementDto>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict);
    }

    private static void MapCategories(RouteGroupBuilder platform)
    {
        platform.MapGet("compliance-profiles", async (int? page, int? pageSize, ReferenceDataService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.ListComplianceProfilesAsync(page, pageSize, cancellationToken)))
            .WithName("listComplianceProfiles")
            .Produces<PageResult<ComplianceProfileDto>>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        var categories = platform.MapGroup("/global-categories");

        categories.MapGet(string.Empty, async (int? page, int? pageSize, string? q, Guid? parentId, GlobalCategoryService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.ListAsync(new GlobalCategoryQuery(page, pageSize, q, parentId), cancellationToken)))
            .WithName("listGlobalCategories")
            .Produces<PageResult<GlobalCategoryDto>>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        categories.MapPost(string.Empty, async (GlobalCategoryWriteRequest request, GlobalCategoryService service, CancellationToken cancellationToken) =>
            {
                var category = await service.CreateAsync(request, cancellationToken);
                return Results.Created($"{V1RouteGroup.Prefix}/platform/global-categories/{category.Id}", category);
            })
            .WithName("createGlobalCategory")
            .WithValidation<GlobalCategoryWriteRequest>()
            .WithIdempotency()
            .Produces<GlobalCategoryDto>(StatusCodes.Status201Created)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status409Conflict)
            .Produces(StatusCodes.Status422UnprocessableEntity);

        categories.MapPut("{categoryId:guid}", async (Guid categoryId, GlobalCategoryUpdateRequest request, GlobalCategoryService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.UpdateAsync(categoryId, request, cancellationToken)))
            .WithName("updateGlobalCategory")
            .WithValidation<GlobalCategoryUpdateRequest>()
            .Produces<GlobalCategoryDto>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict)
            .Produces(StatusCodes.Status422UnprocessableEntity);

        categories.MapDelete("{categoryId:guid}", async (Guid categoryId, GlobalCategoryService service, CancellationToken cancellationToken) =>
            {
                await service.DeleteAsync(categoryId, cancellationToken);
                return Results.NoContent();
            })
            .WithName("deleteGlobalCategory")
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status422UnprocessableEntity);
    }
}
