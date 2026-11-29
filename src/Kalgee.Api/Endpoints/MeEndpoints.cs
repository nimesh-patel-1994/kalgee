using Kalgee.Api.Authorization;
using Kalgee.Api.Filters;
using Kalgee.Application.Access;
using Kalgee.Application.Auth.Dtos;
using Kalgee.Application.Profile;

namespace Kalgee.Api.Endpoints;

/// <summary>The signed-in user's own profile and permissions (TS-003 steps 7 and 9).</summary>
public static class MeEndpoints
{
    public static IEndpointRouteBuilder MapMe(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        var me = app.MapV1().MapGroup("/me").WithTags("Me").RequireAuthorization();

        me.MapGet(string.Empty, async (ProfileService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.GetAsync(cancellationToken)))
            .WithName("getMe")
            .Produces<MeDto>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized);

        me.MapPatch(string.Empty, async (UpdateMeRequest request, ProfileService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.UpdateAsync(request, cancellationToken)))
            .WithName("updateMe")
            .RequireNotImpersonating()
            .WithValidation<UpdateMeRequest>()
            .Produces<MeDto>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status409Conflict);

        me.MapGet("permissions", async (RoleService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.GetMineAsync(cancellationToken)))
            .WithName("getMyPermissions")
            .Produces<MyPermissionsDto>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized);

        return app;
    }
}
