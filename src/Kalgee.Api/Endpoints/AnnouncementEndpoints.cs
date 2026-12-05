using Kalgee.Api.Authorization;
using Kalgee.Application.Common.Paging;
using Kalgee.Application.Platform;

namespace Kalgee.Api.Endpoints;

/// <summary>What a company user sees of the platform's announcements (TS-011 step 5).</summary>
public static class AnnouncementEndpoints
{
    public static IEndpointRouteBuilder MapAnnouncements(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        var announcements = app.MapV1().MapGroup("/announcements").WithTags("Platform administration").RequireAuthorization();

        announcements.MapGet("active", async (int? page, int? pageSize, AnnouncementService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.ListActiveAsync(page, pageSize, cancellationToken)))
            .WithName("listActiveAnnouncements")
            .Produces<PageResult<AnnouncementDto>>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        announcements.MapPost("{announcementId:guid}/dismiss", async (Guid announcementId, AnnouncementService service, CancellationToken cancellationToken) =>
            {
                await service.DismissAsync(announcementId, cancellationToken);
                return Results.NoContent();
            })
            .WithName("dismissAnnouncement")
            .RequireNotImpersonating()
            .WithMetadata(new CrossTenantExemptAttribute("An announcement is shown to every company; dismissing writes the caller's own row only."))
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound);

        return app;
    }
}
