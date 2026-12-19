using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Application.Common.Paging;
using Kalgee.Application.Stock;
using Kalgee.Domain.Sales;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Sales;

/// <summary>Reads of delivery challans (TS-033 steps 2 to 4); the tenant filter limits every query to the caller's company.</summary>
public sealed class DeliveryChallanQueryService
{
    private readonly IAppDbContext _db;

    public DeliveryChallanQueryService(IAppDbContext db) => _db = db;

    /// <summary>Newest first. Index: <c>ix_delivery_challans_company_status_date</c>; <c>q</c> matches the number or the consignee.</summary>
    public async Task<PageResult<DeliveryChallanDto>> ListAsync(DeliveryChallanQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var page = PageRequest.Create(query.Page, query.PageSize);
        var rows = _db.DeliveryChallans.AsNoTracking();
        rows = (query.Status?.TrimToNull() ?? "all") switch
        {
            "all" => rows,
            "open" => rows.Where(c => c.Status == ChallanStatus.Open),
            "closed" => rows.Where(c => c.Status == ChallanStatus.Closed),
            _ => throw new ValidationFailedException("status", "status must be one of: all, open, closed."),
        };
        if (ContractEnums.Parse<ChallanPurpose>(query.Purpose, "purpose") is { } purpose)
        {
            rows = rows.Where(c => c.Purpose == purpose);
        }

        if (query.Q?.TrimToNull() is { } q)
        {
            var upper = q.ToUpperInvariant();
#pragma warning disable CA1304, CA1311, CA1862 // Translated to lower() in the database.
            var lower = q.ToLower();
            rows = rows.Where(c => c.Number.Contains(upper) || c.ConsigneeName.ToLower().Contains(lower));
#pragma warning restore CA1304, CA1311, CA1862
        }

        var total = await rows.LongCountAsync(cancellationToken);
        var challans = await rows.OrderByDescending(c => c.ChallanDate).ThenByDescending(c => c.Id).Skip(page.Skip).Take(page.PageSize)
            .ToListAsync(cancellationToken);
        return PageResult<DeliveryChallanDto>.From(await ToDtosAsync(challans, cancellationToken), page, total);
    }

    public async Task<DeliveryChallanDto> GetAsync(Guid deliveryChallanId, CancellationToken cancellationToken)
    {
        var challan = await _db.DeliveryChallans.AsNoTracking().FirstOrDefaultAsync(c => c.Id == deliveryChallanId, cancellationToken)
            ?? throw new NotFoundException();
        return (await ToDtosAsync([challan], cancellationToken))[0];
    }

    /// <summary>The challans with their lines, the names of their items and the invoices made from them.</summary>
    internal async Task<List<DeliveryChallanDto>> ToDtosAsync(List<DeliveryChallan> challans, CancellationToken cancellationToken)
    {
        var challanIds = challans.Select(c => c.Id).ToList();
        var lines = await _db.DeliveryChallanLines.AsNoTracking().Where(l => challanIds.Contains(l.DeliveryChallanId))
            .OrderBy(l => l.LineNo).ToListAsync(cancellationToken);
        var itemIds = lines.Select(l => l.StockItemId).Distinct().ToList();
        var items = await _db.StockItems.AsNoTracking().Where(i => itemIds.Contains(i.Id)).ToListAsync(cancellationToken);
        var infos = await StockItemNames.ReadAsync(_db, items, cancellationToken);
        var invoices = await _db.SalesInvoices.AsNoTracking().Where(i => i.DeliveryChallanId != null && challanIds.Contains(i.DeliveryChallanId.Value))
            .OrderBy(i => i.InvoiceDate).ThenBy(i => i.Id).Select(i => new { ChallanId = i.DeliveryChallanId!.Value, i.Id, i.Number }).ToListAsync(cancellationToken);

        return [.. challans.Select(c => new DeliveryChallanDto(
            c.Id, c.Number, c.ChallanDate, c.Purpose, c.ConsigneeName, c.Status, c.ValueTotal,
            [.. lines.Where(l => l.DeliveryChallanId == c.Id).Select(l => new DeliveryChallanLineDto(
                l.Id, l.ProductId, infos[l.StockItemId].Name, infos[l.StockItemId].UnitCode, l.StockBatchId, l.BatchNumber, l.ExpiryDate,
                l.Quantity, l.Rate, l.InvoicedQty, l.ReturnedQty, l.OpenQty))],
            [.. invoices.Where(i => i.ChallanId == c.Id).Select(i => new ChallanInvoiceRefDto(i.Id, i.Number))],
            c.Version)
        {
            CustomerId = c.CustomerId,
            ConsigneeAddress = c.ConsigneeAddress,
            Notes = c.Notes,
        })];
    }
}
