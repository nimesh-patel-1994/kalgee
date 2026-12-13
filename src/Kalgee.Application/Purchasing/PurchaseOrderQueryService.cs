using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Application.Common.Paging;
using Kalgee.Application.Stock;
using Kalgee.Domain.Purchasing;
using Kalgee.Domain.Stock;
using Kalgee.Domain.Tax;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Purchasing;

/// <summary>Reads of purchase orders (TS-025 step 7); the tenant filter limits every query to the caller's company.</summary>
public sealed class PurchaseOrderQueryService
{
    private readonly IAppDbContext _db;
    private readonly RequestContext _request;

    public PurchaseOrderQueryService(IAppDbContext db, RequestContext request)
    {
        _db = db;
        _request = request;
    }

    /// <summary>
    /// TS-025.Q1. Indexes: <c>ix_purchase_orders_company_status_date</c> (status, or the company alone),
    /// <c>ix_purchase_orders_company_approval</c> (pending), <c>ix_purchase_orders_company_supplier</c> (supplier),
    /// <c>ux_purchase_orders_company_number</c> (number search within the company).
    /// </summary>
    public async Task<PageResult<PurchaseOrderSummaryDto>> ListAsync(PurchaseOrderQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var page = PageRequest.Create(query.Page, query.PageSize);
        var status = ContractEnums.Parse<PurchaseOrderStatus>(query.Status, "status");
        var approval = ContractEnums.Parse<PurchaseOrderApproval>(query.Approval, "approval");
        var rows = _db.PurchaseOrders.AsNoTracking();
        if (status is { } s)
        {
            rows = rows.Where(o => o.Status == s);
        }

        if (approval is { } a)
        {
            rows = rows.Where(o => o.Approval == a);
        }

        if (query.SupplierId is { } supplierId)
        {
            rows = rows.Where(o => o.SupplierId == supplierId);
        }

        if (query.Q?.TrimToNull() is { } q)
        {
            var wanted = q.ToUpperInvariant();
            rows = rows.Where(o => o.Number.Contains(wanted));
        }

        var sorted = (query.Sort?.TrimToNull() ?? "-orderDate") switch
        {
            "-orderDate" => rows.OrderByDescending(o => o.OrderDate).ThenByDescending(o => o.Id),
            "orderDate" => rows.OrderBy(o => o.OrderDate).ThenBy(o => o.Id),
            "expectedDate" => rows.OrderBy(o => o.ExpectedDate).ThenBy(o => o.Id),
            "-expectedDate" => rows.OrderByDescending(o => o.ExpectedDate).ThenByDescending(o => o.Id),
            _ => throw new ValidationFailedException("sort", "sort must be one of: orderDate, expectedDate (prefix - for descending)."),
        };

        var total = await rows.LongCountAsync(cancellationToken);
        var orders = await sorted.Skip(page.Skip).Take(page.PageSize).ToListAsync(cancellationToken);
        var names = await SupplierNamesAsync([.. orders.Select(o => o.SupplierId).Distinct()], cancellationToken);
        return PageResult<PurchaseOrderSummaryDto>.From(
            [.. orders.Select(o => new PurchaseOrderSummaryDto(
                o.Id, o.Number, o.SupplierId, names[o.SupplierId], o.OrderDate, o.Status, o.Approval, o.GrandTotal, o.Version)
            {
                ExpectedDate = o.ExpectedDate,
            })],
            page,
            total);
    }

    public async Task<PurchaseOrderDto> GetAsync(Guid purchaseOrderId, CancellationToken cancellationToken)
    {
        var order = await _db.PurchaseOrders.AsNoTracking().FirstOrDefaultAsync(o => o.Id == purchaseOrderId, cancellationToken)
            ?? throw new NotFoundException();
        return await ToDtoAsync(order, cancellationToken);
    }

    /// <summary>The order with its lines; the lines come through <c>ux_purchase_order_lines_order_item</c>, the rest by primary key.</summary>
    internal async Task<PurchaseOrderDto> ToDtoAsync(PurchaseOrder order, CancellationToken cancellationToken)
    {
        var lines = await _db.PurchaseOrderLines.AsNoTracking().Where(l => l.PurchaseOrderId == order.Id).OrderBy(l => l.LineNo)
            .ToListAsync(cancellationToken);
        var itemIds = lines.Select(l => l.StockItemId).ToList();
        var items = await _db.StockItems.AsNoTracking().Where(i => itemIds.Contains(i.Id)).ToListAsync(cancellationToken);
        var infos = await StockItemNames.ReadAsync(_db, items, cancellationToken);
        var byId = items.ToDictionary(i => i.Id);
        var productIds = items.Where(i => i.ItemType == StockItemType.FinishedGood).Select(i => i.RefId).ToList();
        var barcodes = await _db.Products.AsNoTracking().Where(p => productIds.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, p => p.Barcode, cancellationToken);
        var supplier = await _db.Suppliers.AsNoTracking().Where(s => s.Id == order.SupplierId).Select(s => new { s.Name, s.StateCode })
            .FirstAsync(cancellationToken);
        var supply = await SupplyOfAsync(lines, supplier.StateCode, cancellationToken);
        var requestedBy = order.ApprovalRequestId is { } requestId
            ? await _db.ApprovalRequests.AsNoTracking().Where(r => r.Id == requestId)
                .Join(_db.Users, r => r.RequestedBy, u => u.Id, (r, u) => u.FullName).FirstOrDefaultAsync(cancellationToken)
            : null;

        return new PurchaseOrderDto(
            order.Id, order.Number, order.SupplierId, supplier.Name, order.OrderDate, order.Status, order.Approval, order.GrandTotal,
            order.Version, supply, order.Subtotal, order.TaxTotal,
            [.. lines.Select(l =>
            {
                var item = byId[l.StockItemId];
                var info = infos[l.StockItemId];
                var split = TaxCalculator.Calculate(l.Taxable, l.IgstRate + l.CgstRate + l.SgstRate, inclusive: false, TaxType.Taxable, supply);
                return new PurchaseOrderLineDto(
                    l.Id, l.StockItemId, item.ItemType, info.Name, info.UnitCode, l.Quantity, l.Rate, l.Taxable,
                    new LineTaxDto(l.IgstRate, l.CgstRate, l.SgstRate, split.Cgst, split.Sgst, split.Igst),
                    l.ReceivedQty, l.BilledQty, l.Quantity - l.ReceivedQty)
                {
                    ItemCode = info.Code,
                    Barcode = item.ItemType == StockItemType.FinishedGood ? barcodes.GetValueOrDefault(item.RefId) : null,
                    HoldingKind = item.HoldingKind,
                    UnitDecimals = info.UnitDecimals,
                };
            })])
        {
            ExpectedDate = order.ExpectedDate,
            Notes = order.Notes,
            RejectionNote = order.RejectionNote,
            RequestedByName = requestedBy,
            SourceAlertId = order.SourceAlertId,
        };
    }

    /// <summary>Within or between states for the company and a supplier in this state.</summary>
    internal async Task<SupplyType> SupplyWithAsync(string supplierStateCode, CancellationToken cancellationToken)
    {
        var companyId = _request.CompanyId ?? throw new ForbiddenException();
        var companyState = await _db.Companies.AsNoTracking().Where(c => c.Id == companyId).Select(c => c.StateCode).FirstAsync(cancellationToken);
        return PlaceOfSupply.Decide(companyState, supplierStateCode);
    }

    /// <summary>The supply the order was saved with, read from its rates; a zero-tax order has none, so today's states decide.</summary>
    private async Task<SupplyType> SupplyOfAsync(List<PurchaseOrderLine> lines, string supplierStateCode, CancellationToken cancellationToken)
    {
        if (lines.Any(l => l.IgstRate > 0))
        {
            return SupplyType.InterState;
        }

        return lines.Any(l => l.CgstRate > 0) ? SupplyType.IntraState : await SupplyWithAsync(supplierStateCode, cancellationToken);
    }

    private async Task<Dictionary<Guid, string>> SupplierNamesAsync(List<Guid> ids, CancellationToken cancellationToken) =>
        await _db.Suppliers.AsNoTracking().Where(s => ids.Contains(s.Id)).ToDictionaryAsync(s => s.Id, s => s.Name, cancellationToken);
}
