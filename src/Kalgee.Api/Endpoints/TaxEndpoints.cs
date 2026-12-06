using Kalgee.Api.Authorization;
using Kalgee.Api.Filters;
using Kalgee.Application.Common.Paging;
using Kalgee.Application.Products;
using Kalgee.Application.Tax;
using Kalgee.Domain.Access;

namespace Kalgee.Api.Endpoints;

/// <summary>The tax master, the default tax of a company, its history and the place of supply (TS-014).</summary>
public static class TaxEndpoints
{
    public static IEndpointRouteBuilder MapTax(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        var v1 = app.MapV1().WithTags("Tax");

        v1.MapGet("tax/systems", async (int? page, int? pageSize, TaxMasterService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.ListSystemsAsync(page, pageSize, cancellationToken)))
            .WithName("listTaxSystems")
            .RequirePermission(ModuleCatalogue.Tax, PermissionAction.View)
            .Produces<PageResult<TaxSystemDto>>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        v1.MapGet("tax/rates", async (int? page, int? pageSize, string? systemCode, TaxMasterService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.ListRatesAsync(page, pageSize, systemCode, cancellationToken)))
            .WithName("listTaxRates")
            .RequirePermission(ModuleCatalogue.Tax, PermissionAction.View)
            .Produces<PageResult<TaxRateDto>>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound);

        v1.MapGet("tax/hsn-codes", async (int? page, int? pageSize, string? q, string? systemCode, TaxMasterService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.ListHsnCodesAsync(page, pageSize, q, systemCode, cancellationToken)))
            .WithName("listHsnCodes")
            .RequirePermission(ModuleCatalogue.Tax, PermissionAction.View)
            .Produces<PageResult<HsnCodeDto>>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound);

        v1.MapGet("company/tax-defaults", async (CompanyTaxDefaultsService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.GetAsync(cancellationToken)))
            .WithName("getCompanyTaxDefaults")
            .RequireCompanyAdmin()
            .Produces<CompanyTaxDefaultsDto>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        v1.MapPut("company/tax-defaults", async (CompanyTaxDefaultsUpdateRequest request, CompanyTaxDefaultsService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.UpdateAsync(request, cancellationToken)))
            .WithName("updateCompanyTaxDefaults")
            .RequireCompanyAdmin()
            .WithValidation<CompanyTaxDefaultsUpdateRequest>()
            .Produces<CompanyTaxDefaultsSavedDto>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status409Conflict)
            .Produces(StatusCodes.Status422UnprocessableEntity);

        v1.MapGet("tax/rate-changes", async (
                int? page, int? pageSize, DateTimeOffset? from, DateTimeOffset? to, string? scope, TaxRateChangeService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.ListAsync(new TaxRateChangeQuery(page, pageSize, from, to, scope), cancellationToken)))
            .WithName("listTaxRateChanges")
            .RequirePermission(ModuleCatalogue.Tax, PermissionAction.View)
            .Produces<PageResult<TaxRateChangeDto>>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        // Any signed-in user: it reads only the own company, and nothing is written.
        v1.MapPost("tax/place-of-supply", async (PlaceOfSupplyRequest request, PlaceOfSupplyService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.CalculateAsync(request, cancellationToken)))
            .WithName("calculatePlaceOfSupply")
            .RequireAuthorization()
            .WithValidation<PlaceOfSupplyRequest>()
            .Produces<PlaceOfSupplyResultDto>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized);


        v1.MapPost("company/tax-defaults/apply-to-products", async (ApplyTaxDefaultRequest request, ProductTaxService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.ApplyDefaultAsync(request.ProductIds, cancellationToken)))
            .WithName("applyTaxDefaultToProducts")
            .RequireCompanyAdmin()
            .WithValidation<ApplyTaxDefaultRequest>()
            .WithIdempotency()
            .Produces<ApplyTaxDefaultResultDto>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict)
            .Produces(StatusCodes.Status422UnprocessableEntity);

        return app;
    }
}
