using Kalgee.Api.Authorization;
using Kalgee.Api.Filters;
using Kalgee.Application.CompanySetup;

namespace Kalgee.Api.Endpoints;

/// <summary>The setup of a company by its Admin (TS-012). Staff are refused whatever their permissions; a 'login as' token is admitted.</summary>
public static class CompanySetupEndpoints
{
    public static IEndpointRouteBuilder MapCompanySetup(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        var v1 = app.MapV1().WithTags("Company settings");

        v1.MapGet("company/profile", async (CompanyProfileService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.GetAsync(cancellationToken)))
            .WithName("getCompanyProfile")
            .RequireCompanySetup()
            .Produces<CompanyProfileDto>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        v1.MapPatch("company/profile", async (CompanyProfileUpdateRequest request, CompanyProfileService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.UpdateAsync(request, cancellationToken)))
            .WithName("updateCompanyProfile")
            .RequireCompanySetup()
            .WithValidation<CompanyProfileUpdateRequest>()
            .Produces<CompanyProfileDto>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status409Conflict);

        v1.MapGet("company/settings", async (CompanySettingsService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.GetAsync(cancellationToken)))
            .WithName("getCompanySettings")
            .RequireCompanySetup()
            .Produces<CompanySettingsDto>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        v1.MapPatch("company/settings", async (CompanySettingsUpdateRequest request, CompanySettingsService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.UpdateAsync(request, cancellationToken)))
            .WithName("updateCompanySettings")
            .RequireCompanySetup()
            .WithValidation<CompanySettingsUpdateRequest>()
            .Produces<CompanySettingsDto>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status409Conflict)
            .Produces(StatusCodes.Status422UnprocessableEntity);

        v1.MapGet("company/master-configuration", async (MasterConfigurationService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.GetAsync(cancellationToken)))
            .WithName("getMasterConfiguration")
            .RequireCompanySetup()
            .Produces<MasterConfigurationDto>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        v1.MapPut("company/master-configuration/{featureCode}", async (string featureCode, MasterConfigurationFeatureUpdateRequest request, MasterConfigurationService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.UpdateAsync(featureCode, request, cancellationToken)))
            .WithName("updateMasterConfigurationFeature")
            .RequireCompanySetup()
            .WithMetadata(new CrossTenantExemptAttribute("The parameter is a feature code of the catalogue, not a record id; the company comes from the token."))
            .WithValidation<MasterConfigurationFeatureUpdateRequest>()
            .Produces<MasterConfigurationFeatureDto>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status409Conflict)
            .Produces(StatusCodes.Status422UnprocessableEntity);

        // Like the subscription invoices on the same page, never through a 'login as' token.
        v1.MapGet("company/subscription", async (MySubscriptionService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.GetAsync(cancellationToken)))
            .WithName("getMySubscription")
            .RequireCompanyAdmin()
            .Produces<MySubscriptionDto>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        return app;
    }
}
