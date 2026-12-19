using Kalgee.Api.Authorization;
using Kalgee.Api.Filters;
using Kalgee.Application.Common.Paging;
using Kalgee.Application.Sales;
using Kalgee.Domain.Access;

namespace Kalgee.Api.Endpoints;

/// <summary>Customer receipts and their allocation, the customer ledger, the receivable ageing and the sales turnover (TS-032).</summary>
public static class ReceivableEndpoints
{
    public static IEndpointRouteBuilder MapReceivables(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        var v1 = app.MapV1().WithTags("Sales");

        v1.MapGet("customer-receipts", async (
                int? page, int? pageSize, Guid? customerId, Guid? salesInvoiceId, bool? unallocatedOnly, CustomerReceiptQueryService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.ListAsync(new CustomerReceiptQuery(page, pageSize, customerId, salesInvoiceId, unallocatedOnly), cancellationToken)))
            .WithName("listCustomerReceipts")
            .RequirePermission(ModuleCatalogue.CustomerReceipts, PermissionAction.View)
            .Produces<PageResult<CustomerReceiptDto>>()
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        v1.MapPost("customer-receipts", async (CustomerReceiptRequest request, CustomerReceiptService service, CancellationToken cancellationToken) =>
            {
                var receipt = await service.CreateAsync(request, cancellationToken);
                return Results.Created($"{V1RouteGroup.Prefix}/customer-receipts/{receipt.Id}", receipt);
            })
            .WithName("createCustomerReceipt")
            .RequirePermission(ModuleCatalogue.CustomerReceipts, PermissionAction.Create)
            .WithValidation<CustomerReceiptRequest>()
            .WithPostingIdempotency()
            .Produces<CustomerReceiptDto>(StatusCodes.Status201Created)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict)
            .Produces(StatusCodes.Status422UnprocessableEntity);

        v1.MapGet("customer-receipts/{customerReceiptId:guid}", async (Guid customerReceiptId, CustomerReceiptQueryService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.GetAsync(customerReceiptId, cancellationToken)))
            .WithName("getCustomerReceipt")
            .RequirePermission(ModuleCatalogue.CustomerReceipts, PermissionAction.View)
            .Produces<CustomerReceiptDto>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound);

        v1.MapPost("customer-receipts/{customerReceiptId:guid}/allocations", async (
                Guid customerReceiptId, ReceiptAllocationRequest request, CustomerReceiptService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.AllocateAsync(customerReceiptId, request, cancellationToken)))
            .WithName("allocateCustomerReceipt")
            .RequirePermission(ModuleCatalogue.CustomerReceipts, PermissionAction.Create)
            .WithValidation<ReceiptAllocationRequest>()
            .WithPostingIdempotency()
            .Produces<CustomerReceiptDto>()
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict)
            .Produces(StatusCodes.Status422UnprocessableEntity);

        v1.MapGet("customers/{customerId:guid}/ledger", async (
                Guid customerId, int? page, int? pageSize, DateOnly? fromDate, DateOnly? toDate, CustomerLedgerService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.LedgerAsync(customerId, new CustomerLedgerQuery(page, pageSize, fromDate, toDate), cancellationToken)))
            .WithName("getCustomerLedger")
            .RequirePermission(ModuleCatalogue.CustomerReceipts, PermissionAction.View)
            .Produces<CustomerLedgerDto>()
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound);

        v1.MapGet("receivables/ageing", async (int? page, int? pageSize, DateOnly? asOf, CustomerLedgerService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.AgeingAsync(new Kalgee.Application.Purchasing.AgeingQuery(page, pageSize, asOf), cancellationToken)))
            .WithName("getReceivableAgeing")
            .RequirePermission(ModuleCatalogue.CustomerReceipts, PermissionAction.View)
            .Produces<ReceivableAgeingDto>()
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        v1.MapGet("sales/turnover", async (string? financialYear, SalesTurnoverService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.GetAsync(financialYear, cancellationToken)))
            .WithName("getSalesTurnover")
            .RequirePermission(ModuleCatalogue.SalesInvoices, PermissionAction.View)
            .Produces<SalesTurnoverDto>()
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        v1.MapPost("sync/sales-invoices", async (SalesSyncRequest request, SalesSyncService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.SyncAsync(request, cancellationToken)))
            .WithName("syncSalesInvoices")
            .RequirePermission(ModuleCatalogue.SalesInvoices, PermissionAction.Create)
            .WithValidation<SalesSyncRequest>()
            .Produces<SalesSyncResponse>()
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        return app;
    }
}
