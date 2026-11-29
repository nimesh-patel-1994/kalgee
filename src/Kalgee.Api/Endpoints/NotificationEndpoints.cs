using Kalgee.Api.Authorization;
using Kalgee.Api.Filters;
using Kalgee.Application.Common.Paging;
using Kalgee.Application.Notifications;

namespace Kalgee.Api.Endpoints;

/// <summary>The caller's own notifications and email preferences (TS-009 step 5).</summary>
public static class NotificationEndpoints
{
    public static IEndpointRouteBuilder MapNotifications(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        var notifications = app.MapV1().MapGroup("/notifications").WithTags("Notifications").RequireAuthorization();

        notifications.MapGet("", async (int? page, int? pageSize, DateTimeOffset? from, DateTimeOffset? to, bool? unreadOnly, NotificationInboxService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.ListAsync(new NotificationQuery(page, pageSize, from, to, unreadOnly), cancellationToken)))
            .WithName("listNotifications")
            .Produces<PageResult<NotificationDto>>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        notifications.MapGet("unread-count", async (NotificationInboxService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.UnreadCountAsync(cancellationToken)))
            .WithName("getUnreadNotificationCount")
            .Produces<UnreadCountDto>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        notifications.MapPost("{notificationId:guid}/read", async (Guid notificationId, NotificationInboxService service, CancellationToken cancellationToken) =>
            {
                await service.MarkReadAsync(notificationId, cancellationToken);
                return Results.NoContent();
            })
            .WithName("markNotificationRead")
            .RequireNotImpersonating()
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound);

        notifications.MapPost("read-all", async (NotificationInboxService service, CancellationToken cancellationToken) =>
            {
                await service.MarkAllReadAsync(cancellationToken);
                return Results.NoContent();
            })
            .WithName("markAllNotificationsRead")
            .RequireNotImpersonating()
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        var preferences = app.MapV1().MapGroup("/me/notification-preferences").WithTags("Notifications").RequireAuthorization();

        preferences.MapGet("", async (NotificationInboxService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.GetPreferencesAsync(cancellationToken)))
            .WithName("getNotificationPreferences")
            .RequireNotImpersonating()
            .Produces<NotificationPreferencesDto>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        preferences.MapPut("", async (NotificationPreferencesDto request, NotificationInboxService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.UpdatePreferencesAsync(request, cancellationToken)))
            .WithName("updateNotificationPreferences")
            .RequireNotImpersonating()
            .WithValidation<NotificationPreferencesDto>()
            .Produces<NotificationPreferencesDto>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        return app;
    }
}
