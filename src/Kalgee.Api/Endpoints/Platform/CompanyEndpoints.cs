using Kalgee.Api.Authorization;
using Kalgee.Api.Filters;
using Kalgee.Application.Auth;
using Kalgee.Application.Common.Paging;
using Kalgee.Application.Companies;

namespace Kalgee.Api.Endpoints.Platform;

/// <summary>Companies, their Admin, 'login as' and usage (TS-005, TS-006). Super Admin only; impersonation tokens are refused.</summary>
public static class CompanyEndpoints
{
    public static IEndpointRouteBuilder MapCompanies(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        var companies = app.MapV1().MapGroup("/platform/companies").WithTags("Platform companies").RequireSuperAdmin();
        MapProfile(companies);
        MapStatus(companies);
        MapAdmin(companies);
        MapSupport(companies);

        // The one platform route that takes the impersonation token: it ends that session.
        app.MapV1().MapGroup("/platform/impersonation").WithTags("Platform companies").RequireImpersonation()
            .MapPost("end", async (ImpersonationService service, CancellationToken cancellationToken) =>
            {
                await service.EndAsync(cancellationToken);
                return Results.NoContent();
            })
            .WithName("endImpersonation")
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        return app;
    }

    private static void MapProfile(RouteGroupBuilder companies)
    {
        companies.MapGet(string.Empty, async (int? page, int? pageSize, string? q, string? status, bool? includeDeleted, string? sort, CompanyService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.ListAsync(new CompanyListQuery(page, pageSize, q, status, includeDeleted, sort), cancellationToken)))
            .WithName("listCompanies")
            .Produces<PageResult<CompanySummaryDto>>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        companies.MapPost(string.Empty, async (CompanyCreateRequest request, CompanyService service, CancellationToken cancellationToken) =>
            {
                var company = await service.CreateAsync(request, cancellationToken);
                return Results.Created($"{V1RouteGroup.Prefix}/platform/companies/{company.Id}", company);
            })
            .WithName("createCompany")
            .WithValidation<CompanyCreateRequest>()
            .WithIdempotency()
            .Produces<CompanyDto>(StatusCodes.Status201Created)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status409Conflict)
            .Produces(StatusCodes.Status422UnprocessableEntity);

        companies.MapGet("{companyId:guid}", async (Guid companyId, CompanyService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.GetAsync(companyId, cancellationToken)))
            .WithName("getCompany")
            .Produces<CompanyDto>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound);

        companies.MapPatch("{companyId:guid}", async (Guid companyId, CompanyUpdateRequest request, CompanyService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.UpdateAsync(companyId, request, cancellationToken)))
            .WithName("updateCompany")
            .WithValidation<CompanyUpdateRequest>()
            .Produces<CompanyDto>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict);

        companies.MapDelete("{companyId:guid}", async (Guid companyId, CompanyService service, CancellationToken cancellationToken) =>
            {
                await service.DeleteAsync(companyId, cancellationToken);
                return Results.NoContent();
            })
            .WithName("deleteCompany")
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound);
    }

    private static void MapStatus(RouteGroupBuilder companies)
    {
        companies.MapPost("{companyId:guid}/status", async (Guid companyId, CompanyStatusChangeRequest request, CompanyStatusService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.ChangeAsync(companyId, request, cancellationToken)))
            .WithName("changeCompanyStatus")
            .WithValidation<CompanyStatusChangeRequest>()
            .Produces<CompanyDto>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict)
            .Produces(StatusCodes.Status422UnprocessableEntity);

        companies.MapGet("{companyId:guid}/status-history", async (Guid companyId, int? page, int? pageSize, CompanyStatusService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.ListHistoryAsync(companyId, page, pageSize, cancellationToken)))
            .WithName("listCompanyStatusHistory")
            .Produces<PageResult<CompanyStatusHistoryEntryDto>>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound);
    }

    private static void MapAdmin(RouteGroupBuilder companies)
    {
        companies.MapGet("{companyId:guid}/admin", async (Guid companyId, CompanyAdminService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.GetAsync(companyId, cancellationToken)))
            .WithName("getCompanyAdmin")
            .Produces<CompanyAdminDto>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound);

        companies.MapPost("{companyId:guid}/admin", async (Guid companyId, CompanyAdminCreateRequest request, CompanyAdminService service, CancellationToken cancellationToken) =>
            {
                var admin = await service.CreateAsync(companyId, request, cancellationToken);
                return Results.Created($"{V1RouteGroup.Prefix}/platform/companies/{companyId}/admin", admin);
            })
            .WithName("createCompanyAdmin")
            .WithValidation<CompanyAdminCreateRequest>()
            .WithIdempotency()
            .Produces<CompanyAdminDto>(StatusCodes.Status201Created)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict);

        companies.MapPatch("{companyId:guid}/admin", async (Guid companyId, CompanyAdminUpdateRequest request, CompanyAdminService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.UpdateAsync(companyId, request, cancellationToken)))
            .WithName("updateCompanyAdmin")
            .WithValidation<CompanyAdminUpdateRequest>()
            .Produces<CompanyAdminDto>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict);

        companies.MapPost("{companyId:guid}/admin/reset-credentials", async (Guid companyId, CompanyAdminService service, CancellationToken cancellationToken) =>
            {
                await service.ResetCredentialsAsync(companyId, cancellationToken);
                return Results.Accepted();
            })
            .WithName("resetCompanyAdminCredentials")
            .Produces(StatusCodes.Status202Accepted)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound);
    }

    private static void MapSupport(RouteGroupBuilder companies)
    {
        companies.MapPost("{companyId:guid}/impersonation", async (Guid companyId, ImpersonationStartRequest request, ImpersonationService service, HttpContext http, CancellationToken cancellationToken) =>
            {
                var client = new ClientInfo(http.Request.Headers.UserAgent.ToString(), http.Connection.RemoteIpAddress);
                var token = await service.StartAsync(companyId, request, client, cancellationToken);
                return Results.Json(token, statusCode: StatusCodes.Status201Created);
            })
            .WithName("startImpersonation")
            .WithValidation<ImpersonationStartRequest>()
            .Produces<ImpersonationTokenDto>(StatusCodes.Status201Created)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound);

        companies.MapGet("{companyId:guid}/usage", async (Guid companyId, UsageService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.GetAsync(companyId, cancellationToken)))
            .WithName("getCompanyUsage")
            .Produces<CompanyUsageDto>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound);
    }
}
