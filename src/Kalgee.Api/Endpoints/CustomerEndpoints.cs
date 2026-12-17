using Kalgee.Api.Authorization;
using Kalgee.Api.Filters;
using Kalgee.Application.Common.Paging;
using Kalgee.Application.Sales;
using Kalgee.Domain.Access;

namespace Kalgee.Api.Endpoints;

/// <summary>Customers (TS-030 step 1; minimal record until WB-2.3.1).</summary>
public static class CustomerEndpoints
{
    public static IEndpointRouteBuilder MapCustomers(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        var v1 = app.MapV1().WithTags("Sales");

        v1.MapGet("customers", async (
                int? page, int? pageSize, string? q, string? customerType, bool? active, CustomerQueryService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.ListAsync(new CustomerQuery(page, pageSize, q, customerType, active), cancellationToken)))
            .WithName("listCustomers")
            .RequirePermission(ModuleCatalogue.Customers, PermissionAction.View)
            .Produces<PageResult<CustomerDto>>()
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        v1.MapPost("customers", async (CustomerWriteRequest request, CustomerService service, CancellationToken cancellationToken) =>
            {
                var customer = await service.CreateAsync(request, cancellationToken);
                return Results.Created($"{V1RouteGroup.Prefix}/customers/{customer.Id}", customer);
            })
            .WithName("createCustomer")
            .RequirePermission(ModuleCatalogue.Customers, PermissionAction.Create)
            .WithValidation<CustomerWriteRequest>()
            .WithIdempotency()
            .Produces<CustomerDto>(StatusCodes.Status201Created)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        v1.MapGet("customers/{customerId:guid}", async (Guid customerId, CustomerQueryService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.GetAsync(customerId, cancellationToken)))
            .WithName("getCustomer")
            .RequirePermission(ModuleCatalogue.Customers, PermissionAction.View)
            .Produces<CustomerDto>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound);

        v1.MapPut("customers/{customerId:guid}", async (Guid customerId, CustomerUpdateRequest request, CustomerService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.UpdateAsync(customerId, request, cancellationToken)))
            .WithName("updateCustomer")
            .RequirePermission(ModuleCatalogue.Customers, PermissionAction.Edit)
            .WithValidation<CustomerUpdateRequest>()
            .Produces<CustomerDto>()
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict);

        return app;
    }
}
