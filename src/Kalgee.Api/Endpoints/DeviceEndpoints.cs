using Kalgee.Api.Authorization;
using Kalgee.Api.Filters;
using Kalgee.Application.Auth.Dtos;
using Kalgee.Application.Devices;

namespace Kalgee.Api.Endpoints;

/// <summary>Push token of the current device session (TS-002 step 8).</summary>
public static class DeviceEndpoints
{
    public static IEndpointRouteBuilder MapDevices(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        var devices = app.MapV1().MapGroup("/devices").WithTags("Devices").RequireAuthorization();

        devices.MapPut("current/push-token", async (PushTokenRequest request, DeviceService service, CancellationToken cancellationToken) =>
            {
                await service.RegisterPushTokenAsync(request, cancellationToken);
                return Results.NoContent();
            })
            .WithName("registerPushToken")
            .RequireNotImpersonating()
            .WithValidation<PushTokenRequest>()
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        devices.MapDelete("current/push-token", async (DeviceService service, CancellationToken cancellationToken) =>
            {
                await service.RemovePushTokenAsync(cancellationToken);
                return Results.NoContent();
            })
            .WithName("removePushToken")
            .RequireNotImpersonating()
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        return app;
    }
}
