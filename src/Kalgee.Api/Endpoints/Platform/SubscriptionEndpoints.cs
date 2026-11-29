using Kalgee.Api.Authorization;
using Kalgee.Api.Filters;
using Kalgee.Application.Common.Paging;
using Kalgee.Application.Subscriptions;

namespace Kalgee.Api.Endpoints.Platform;

/// <summary>The subscription of a company (TS-008). Super Admin only; impersonation tokens are refused.</summary>
public static class SubscriptionEndpoints
{
    public static IEndpointRouteBuilder MapSubscriptions(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        var subscription = app.MapV1().MapGroup("/platform/companies/{companyId:guid}/subscription").WithTags("Subscriptions").RequireSuperAdmin();

        subscription.MapGet(string.Empty, async (Guid companyId, SubscriptionService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.GetAsync(companyId, cancellationToken)))
            .WithName("getCompanySubscription")
            .Produces<CompanySubscriptionDto>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound);

        subscription.MapPost("actions", async (Guid companyId, SubscriptionActionRequest request, SubscriptionService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.ApplyAsync(companyId, request, cancellationToken)))
            .WithName("applySubscriptionAction")
            .WithValidation<SubscriptionActionRequest>()
            .WithIdempotency()
            .Produces<CompanySubscriptionDto>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict)
            .Produces(StatusCodes.Status422UnprocessableEntity);

        subscription.MapGet("events", async (Guid companyId, int? page, int? pageSize, SubscriptionService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.ListEventsAsync(companyId, page, pageSize, cancellationToken)))
            .WithName("listSubscriptionEvents")
            .Produces<PageResult<SubscriptionEventDto>>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound);

        return app;
    }
}
