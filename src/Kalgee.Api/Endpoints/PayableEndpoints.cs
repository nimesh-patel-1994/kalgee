using Kalgee.Api.Authorization;
using Kalgee.Api.Filters;
using Kalgee.Application.Common.Paging;
using Kalgee.Application.Purchasing;
using Kalgee.Domain.Access;

namespace Kalgee.Api.Endpoints;

/// <summary>Debit notes (supplier returns), supplier payments and their allocation, the supplier ledger and the payable ageing (TS-028).</summary>
public static class PayableEndpoints
{
    public static IEndpointRouteBuilder MapPayables(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        var v1 = app.MapV1().WithTags("Purchasing");

        v1.MapGet("debit-notes", async (int? page, int? pageSize, Guid? supplierId, Guid? purchaseBillId, DebitNoteQueryService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.ListAsync(new DebitNoteQuery(page, pageSize, supplierId, purchaseBillId), cancellationToken)))
            .WithName("listDebitNotes")
            .RequirePermission(ModuleCatalogue.PurchaseReturns, PermissionAction.View)
            .Produces<PageResult<DebitNoteDto>>()
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        v1.MapPost("debit-notes", async (DebitNoteRequest request, DebitNoteService service, CancellationToken cancellationToken) =>
            {
                var note = await service.CreateAsync(request, cancellationToken);
                return Results.Created($"{V1RouteGroup.Prefix}/debit-notes/{note.Id}", note);
            })
            .WithName("createDebitNote")
            .RequirePermission(ModuleCatalogue.PurchaseReturns, PermissionAction.Create)
            .WithValidation<DebitNoteRequest>()
            .WithPostingIdempotency()
            .Produces<DebitNoteDto>(StatusCodes.Status201Created)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict)
            .Produces(StatusCodes.Status422UnprocessableEntity);

        v1.MapGet("debit-notes/{debitNoteId:guid}", async (Guid debitNoteId, DebitNoteQueryService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.GetAsync(debitNoteId, cancellationToken)))
            .WithName("getDebitNote")
            .RequirePermission(ModuleCatalogue.PurchaseReturns, PermissionAction.View)
            .Produces<DebitNoteDto>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound);

        v1.MapGet("supplier-payments", async (
                int? page, int? pageSize, Guid? supplierId, bool? unallocatedOnly, SupplierPaymentQueryService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.ListAsync(new SupplierPaymentQuery(page, pageSize, supplierId, unallocatedOnly), cancellationToken)))
            .WithName("listSupplierPayments")
            .RequirePermission(ModuleCatalogue.SupplierPayments, PermissionAction.View)
            .Produces<PageResult<SupplierPaymentDto>>()
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        v1.MapPost("supplier-payments", async (SupplierPaymentRequest request, SupplierPaymentService service, CancellationToken cancellationToken) =>
            {
                var payment = await service.CreateAsync(request, cancellationToken);
                return Results.Created($"{V1RouteGroup.Prefix}/supplier-payments/{payment.Id}", payment);
            })
            .WithName("createSupplierPayment")
            .RequirePermission(ModuleCatalogue.SupplierPayments, PermissionAction.Create)
            .WithValidation<SupplierPaymentRequest>()
            .WithPostingIdempotency()
            .Produces<SupplierPaymentDto>(StatusCodes.Status201Created)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict)
            .Produces(StatusCodes.Status422UnprocessableEntity);

        v1.MapGet("supplier-payments/{supplierPaymentId:guid}", async (Guid supplierPaymentId, SupplierPaymentQueryService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.GetAsync(supplierPaymentId, cancellationToken)))
            .WithName("getSupplierPayment")
            .RequirePermission(ModuleCatalogue.SupplierPayments, PermissionAction.View)
            .Produces<SupplierPaymentDto>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound);

        v1.MapPost("supplier-payments/{supplierPaymentId:guid}/allocations", async (
                Guid supplierPaymentId, AllocationRequest request, SupplierPaymentService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.AllocateAsync(supplierPaymentId, request, cancellationToken)))
            .WithName("allocateSupplierPayment")
            .RequirePermission(ModuleCatalogue.SupplierPayments, PermissionAction.Create)
            .WithValidation<AllocationRequest>()
            .WithPostingIdempotency()
            .Produces<SupplierPaymentDto>()
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict)
            .Produces(StatusCodes.Status422UnprocessableEntity);

        v1.MapGet("suppliers/{supplierId:guid}/ledger", async (
                Guid supplierId, int? page, int? pageSize, DateOnly? fromDate, DateOnly? toDate, SupplierLedgerService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.LedgerAsync(supplierId, new SupplierLedgerQuery(page, pageSize, fromDate, toDate), cancellationToken)))
            .WithName("getSupplierLedger")
            .RequirePermission(ModuleCatalogue.SupplierPayments, PermissionAction.View)
            .Produces<SupplierLedgerDto>()
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound);

        v1.MapGet("payables/ageing", async (int? page, int? pageSize, DateOnly? asOf, SupplierLedgerService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.AgeingAsync(new AgeingQuery(page, pageSize, asOf), cancellationToken)))
            .WithName("getPayableAgeing")
            .RequirePermission(ModuleCatalogue.SupplierPayments, PermissionAction.View)
            .Produces<PayableAgeingDto>()
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        return app;
    }
}
