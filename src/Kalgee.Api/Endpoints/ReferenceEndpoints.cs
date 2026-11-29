using Kalgee.Application.Common.Paging;
using Kalgee.Application.Reference;

namespace Kalgee.Api.Endpoints;

/// <summary>Platform reference data for any signed-in user (TS-005 step 8).</summary>
public static class ReferenceEndpoints
{
    public static IEndpointRouteBuilder MapReference(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        app.MapV1().MapGroup("/reference").WithTags("Reference").RequireAuthorization()
            .MapGet("gst-states", async (int? page, int? pageSize, ReferenceDataService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.ListGstStatesAsync(page, pageSize, cancellationToken)))
            .WithName("listGstStates")
            .Produces<PageResult<GstStateDto>>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized);

        return app;
    }
}
