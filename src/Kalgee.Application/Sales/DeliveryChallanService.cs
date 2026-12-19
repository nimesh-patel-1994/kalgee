using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Application.Common.Idempotency;
using Kalgee.Application.Purchasing;
using Kalgee.Application.Stock;
using Kalgee.Domain.Sales;
using Kalgee.Domain.Stock;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Sales;

/// <summary>
/// Stock sent out without a sale and the return of what is not sold (REQ-088, TS-033 steps 2 and 4, SEC-BE-026). Stock leaves and comes
/// back only through <see cref="StockPostingService"/>; the challan row is locked before its quantities are read and before the items;
/// the number is taken last. Invoicing from a challan is in <see cref="SalesInvoiceService"/>.
/// </summary>
public sealed class DeliveryChallanService
{
    private const string IssueSourceType = "delivery-challan";
    private const string ReturnSourceType = "delivery-challan-return";

    private readonly IAppDbContext _db;
    private readonly DeliveryChallanQueryService _queries;
    private readonly DocumentNumberService _numbers;
    private readonly StockPostingService _stock;
    private readonly IHsnRequirement _hsn;
    private readonly RequestContext _request;
    private readonly IClock _clock;
    private readonly IIdempotencyContext _idempotency;

    public DeliveryChallanService(
        IAppDbContext db,
        DeliveryChallanQueryService queries,
        DocumentNumberService numbers,
        StockPostingService stock,
        IHsnRequirement hsn,
        RequestContext request,
        IClock clock,
        IIdempotencyContext idempotency)
    {
        _db = db;
        _queries = queries;
        _numbers = numbers;
        _stock = stock;
        _hsn = hsn;
        _request = request;
        _clock = clock;
        _idempotency = idempotency;
    }

    private Guid CompanyId => _request.CompanyId ?? throw new ForbiddenException();

    public async Task<DeliveryChallanDto> CreateAsync(DeliveryChallanRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var today = await CompanyCalendar.TodayAsync(_db, CompanyId, _clock.UtcNow, cancellationToken);
        var challanDate = request.ChallanDate ?? today;
        if (challanDate > today)
        {
            throw new ValidationFailedException("challanDate", "The challan date cannot be in the future.");
        }

        Customer? customer = null;
        if (request.CustomerId is { } customerId)
        {
            customer = await _db.Customers.AsNoTracking().FirstOrDefaultAsync(c => c.Id == customerId, cancellationToken) ?? throw new NotFoundException();
            if (!customer.Active)
            {
                throw new BusinessRuleException(SalesProblemCodes.CustomerInactive, "The customer is inactive.");
            }
        }

        var productIds = request.Lines.Select(l => l.ProductId).Distinct().ToList();
        var products = await _db.Products.AsNoTracking().Where(p => productIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, cancellationToken);
        if (products.Count != productIds.Count)
        {
            throw new NotFoundException();
        }

        var items = await _db.StockItems.AsNoTracking()
            .Where(i => i.ItemType == StockItemType.FinishedGood && productIds.Contains(i.RefId))
            .ToDictionaryAsync(i => i.RefId, cancellationToken);
        for (var i = 0; i < request.Lines.Count; i++)
        {
            var product = products[request.Lines[i].ProductId];
            if (!product.Active || !items.ContainsKey(product.Id))
            {
                throw new BusinessRuleException(SalesProblemCodes.ProductNotSellable, $"{product.Name} cannot be sent out.")
                {
                    Extensions = new Dictionary<string, object> { ["lineIndex"] = i },
                };
            }
        }

        var infos = await StockItemNames.ReadAsync(_db, [.. items.Values], cancellationToken);
        for (var i = 0; i < request.Lines.Count; i++)
        {
            NewHoldings.EnsureQuantity(request.Lines[i].Quantity, infos[items[request.Lines[i].ProductId].Id], $"lines[{i}].quantity");
        }

        await HsnRequirementCheck.EnsureAsync(
            _hsn, CompanyId, challanDate, request.Lines.Select((l, i) => (i, products[l.ProductId].Name, products[l.ProductId].HsnCode)), cancellationToken);

        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);
        var challanId = Guid.CreateVersion7();
        // Lines with a chosen batch first, so that FEFO lines cannot use up what was chosen.
        var order = Enumerable.Range(0, request.Lines.Count).OrderBy(i => request.Lines[i].BatchId is null).ToList();
        var posted = await _stock.PostAsync(
            new StockPostingRequest(
                MovementSource.Issue,
                [.. order.Select(i => (StockLine)new IssueLine(items[request.Lines[i].ProductId].Id, request.Lines[i].Quantity, request.Lines[i].BatchId)
                {
                    SellableOn = challanDate,
                    RequestLine = i,
                })])
            {
                SourceType = IssueSourceType,
                SourceId = challanId,
            },
            cancellationToken);

        // One stored line per batch taken, in request order.
        var parts = posted.Movements
            .Select((m, i) => (RequestLine: order[posted.LineOfMovement[i]], Batch: (StockBatch)posted.Holdings[m.StockBatchId!.Value], Quantity: -m.QtyDelta))
            .OrderBy(p => p.RequestLine)
            .ToList();

        var number = await _numbers.NextAsync(DeliveryChallan.SeriesCode, CompanyId, challanDate, _clock.UtcNow, cancellationToken);
        var lines = parts.Select((p, n) =>
        {
            var product = products[request.Lines[p.RequestLine].ProductId];
            return new DeliveryChallanLine
            {
                DeliveryChallanId = challanId,
                LineNo = (short)(n + 1),
                ProductId = product.Id,
                StockItemId = items[product.Id].Id,
                StockBatchId = p.Batch.Id,
                BatchNumber = p.Batch.Number,
                ExpiryDate = p.Batch.ExpiryDate!.Value,
                Quantity = p.Quantity,
                Rate = p.Batch.SellingPrice,
            };
        }).ToList();
        var challan = new DeliveryChallan(challanId)
        {
            Number = number,
            ChallanDate = challanDate,
            Purpose = request.Purpose,
            CustomerId = customer?.Id,
            ConsigneeName = request.ConsigneeName.TrimToNull() ?? customer!.Name,
            ConsigneeAddress = request.ConsigneeAddress.TrimToNull() ?? (customer is null ? null : SalesInvoiceService.BillingAddress(customer)),
            Status = ChallanStatus.Open,
            ValueTotal = lines.Sum(l => SalesTotals.Gross(l.Quantity, l.Rate)),
            Notes = request.Notes.TrimToNull(),
        };
        _db.DeliveryChallans.Add(challan);
        _db.DeliveryChallanLines.AddRange(lines);

        await _db.SaveChangesAsync(cancellationToken);
        var dto = await _queries.GetAsync(challan.Id, cancellationToken);
        await _idempotency.CompleteInTransactionAsync(201, dto, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return dto;
    }

    /// <summary>Brings unsold stock back to the batches it left (TS-033 step 4); the challan closes when nothing is open.</summary>
    public async Task<DeliveryChallanDto> ReturnStockAsync(Guid deliveryChallanId, ChallanReturnRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);
        await ReceivableLocks.ChallanAsync(_db, CompanyId, deliveryChallanId, cancellationToken);
        var challan = await _db.DeliveryChallans.FirstAsync(c => c.Id == deliveryChallanId, cancellationToken);
        if (challan.Status == ChallanStatus.Closed)
        {
            throw new BusinessRuleException(SalesProblemCodes.ChallanClosed, "The challan is closed: nothing is left to return.");
        }

        // Read after the lock, tracked: the open quantities are the committed ones and are written back below.
        var lines = await _db.DeliveryChallanLines.Where(l => l.DeliveryChallanId == challan.Id).ToListAsync(cancellationToken);
        var byId = lines.ToDictionary(l => l.Id);
        if (request.Lines.Any(l => !byId.ContainsKey(l.DeliveryChallanLineId)))
        {
            throw new NotFoundException();
        }

        var itemIds = lines.Select(l => l.StockItemId).Distinct().ToList();
        var items = await _db.StockItems.AsNoTracking().Where(i => itemIds.Contains(i.Id)).ToListAsync(cancellationToken);
        var infos = await StockItemNames.ReadAsync(_db, items, cancellationToken);
        for (var i = 0; i < request.Lines.Count; i++)
        {
            var line = byId[request.Lines[i].DeliveryChallanLineId];
            NewHoldings.EnsureQuantity(request.Lines[i].Quantity, infos[line.StockItemId], $"lines[{i}].quantity");
            if (ChallanRules.Refusal(request.Lines[i].Quantity, line.OpenQty) is { } refusal)
            {
                throw new BusinessRuleException(SalesProblemCodes.ChallanQuantityExceeded, refusal)
                {
                    Extensions = new Dictionary<string, object>
                    {
                        ["lineIndex"] = i,
                        ["deliveryChallanLineId"] = line.Id,
                        ["open"] = line.OpenQty,
                        ["requested"] = request.Lines[i].Quantity,
                    },
                };
            }
        }

        await _stock.PostAsync(
            new StockPostingRequest(
                MovementSource.Return,
                [.. request.Lines.Select(l =>
                {
                    var line = byId[l.DeliveryChallanLineId];
                    return (StockLine)new IncreaseLine(line.StockItemId, line.StockBatchId, l.Quantity);
                })])
            {
                SourceType = ReturnSourceType,
                SourceId = challan.Id,
            },
            cancellationToken);
        foreach (var l in request.Lines)
        {
            byId[l.DeliveryChallanLineId].ReturnedQty += l.Quantity;
        }

        challan.Status = ChallanRules.StatusOf(lines.Select(l => (l.Quantity, l.InvoicedQty, l.ReturnedQty)));
        await _db.SaveChangesAsync(cancellationToken);
        var dto = await _queries.GetAsync(challan.Id, cancellationToken);
        await _idempotency.CompleteInTransactionAsync(200, dto, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return dto;
    }
}
