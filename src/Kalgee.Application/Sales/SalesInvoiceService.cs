using System.Data.Common;
using System.Globalization;

using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Application.Common.Idempotency;
using Kalgee.Application.Purchasing;
using Kalgee.Application.Stock;
using Kalgee.Application.Tax;
using Kalgee.Domain.Billing;
using Kalgee.Domain.Companies;
using Kalgee.Domain.CompanySetup;
using Kalgee.Domain.Products;
using Kalgee.Domain.Sales;
using Kalgee.Domain.Stock;
using Kalgee.Domain.Tax;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Sales;

/// <summary>
/// Preview, issue and cancel of sales invoices (REQ-041 to REQ-043, TS-030, SEC-BE-026, SEC-BE-027). The preview and the issue apply
/// the same rules; only the issue locks, moves stock and takes a number. Lock order: the invoice row, then the items (in the
/// engine), then the number series last.
/// </summary>
public sealed class SalesInvoiceService
{
    private const string SourceType = "sales-invoice";
    private const string CancelSourceType = "sales-invoice-cancel";
    private const string LockNotAvailable = "55P03";
    private const decimal MaxTotal = 9_999_999_999_999_999.99m;

    private readonly IAppDbContext _db;
    private readonly SalesInvoiceQueryService _queries;
    private readonly DocumentNumberService _numbers;
    private readonly StockPostingService _stock;
    private readonly RequestContext _request;
    private readonly IClock _clock;
    private readonly IIdempotencyContext _idempotency;

    public SalesInvoiceService(
        IAppDbContext db,
        SalesInvoiceQueryService queries,
        DocumentNumberService numbers,
        StockPostingService stock,
        RequestContext request,
        IClock clock,
        IIdempotencyContext idempotency)
    {
        _db = db;
        _queries = queries;
        _numbers = numbers;
        _stock = stock;
        _request = request;
        _clock = clock;
        _idempotency = idempotency;
    }

    private Guid CompanyId => _request.CompanyId ?? throw new ForbiddenException();

    /// <summary>The invoice as it would be saved: nothing saved, no lock; line problems are listed instead of refused (TS-030 step 4).</summary>
    public async Task<SalesInvoicePreviewDto> PreviewAsync(SalesInvoiceRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var draft = await DraftAsync(request, cancellationToken);
        await EnsureNotBeforeLastAsync(draft.InvoiceDate, cancellationToken);

        var problems = new List<SalesPreviewProblemDto>();
        var parts = await PreviewPartsAsync(request, draft, problems, cancellationToken);
        var priced = Price(request, draft, parts);
        foreach (var line in priced.Lines)
        {
            if (!IsWithinMrp(line, draft))
            {
                problems.Add(new SalesPreviewProblemDto(line.Part.RequestLine, SalesPreviewProblemCode.PriceAboveMrp, AboveMrp(line, draft))
                {
                    Mrp = line.Part.Batch.Mrp,
                });
            }
        }

        var sums = priced.Sums;
        return new SalesInvoicePreviewDto(
            draft.Suggested,
            draft.InvoiceType,
            draft.PlaceOfSupply,
            draft.PlaceOfSupplySource,
            draft.Supply,
            await GstRatesAsync(cancellationToken),
            [.. priced.Lines.Select((line, i) =>
            {
                var amount = sums.Lines[i];
                var batch = line.Part.Batch;
                return new SalesPreviewLineDto(
                    line.Part.RequestLine, batch.Id, batch.Number, batch.ExpiryDate!.Value, batch.Mrp, line.Part.Quantity, line.Rate,
                    line.Discount, amount.Amounts.TaxableValue, SalesInvoiceQueryService.Tax(amount), amount.Total);
            })],
            [.. problems.OrderBy(p => p.RequestLineIndex)],
            sums.TaxableTotal,
            sums.Cgst,
            sums.Sgst,
            sums.Igst,
            sums.ChargesTotal,
            sums.RoundOff,
            sums.GrandTotal);
    }

    public async Task<SalesInvoiceDto> CreateAsync(SalesInvoiceRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);
        var draft = await DraftAsync(request, cancellationToken);
        var invoiceId = Guid.CreateVersion7();

        // Stock first: the engine locks the items in id order, takes FEFO batches that have not expired and refuses a shortfall.
        var order = AllocationOrder(request);
        var posted = await _stock.PostAsync(
            new StockPostingRequest(
                MovementSource.Sale,
                [.. order.Select(i => (StockLine)new IssueLine(draft.ItemOf(request.Lines[i]).Id, request.Lines[i].Quantity, request.Lines[i].BatchId)
                {
                    SellableOn = draft.Today,
                    RequestLine = i,
                })])
            {
                SourceType = SourceType,
                SourceId = invoiceId,
            },
            cancellationToken);

        // One stored line per batch taken (OQ-71), in request order.
        var parts = posted.Movements
            .Select((m, i) => new Part(order[posted.LineOfMovement[i]], (StockBatch)posted.Holdings[m.StockBatchId!.Value], -m.QtyDelta))
            .OrderBy(p => p.RequestLine)
            .ToList();
        var priced = Price(request, draft, parts);
        if (priced.Lines.FirstOrDefault(l => !IsWithinMrp(l, draft)) is { } above)
        {
            throw new BusinessRuleException(SalesProblemCodes.PriceAboveMrp, AboveMrp(above, draft))
            {
                Extensions = new Dictionary<string, object> { ["lineIndex"] = above.Part.RequestLine, ["mrp"] = above.Part.Batch.Mrp },
            };
        }

        var sums = priced.Sums;
        if (sums.GrandTotal is < 0 or > MaxTotal)
        {
            throw new ValidationFailedException("lines", "The invoice total is out of range.");
        }

        // The number last (lock order). The series row is held until commit, so the date check below sees every earlier invoice.
        var prefix = await _db.CompanySettings.AsNoTracking().Select(s => s.InvoicePrefix).FirstOrDefaultAsync(cancellationToken)
            ?? new CompanySettings().InvoicePrefix;
        var number = await _numbers.NextAsync(
            DocumentNumberService.SalesInvoice, prefix, CompanyId, draft.InvoiceDate, _clock.UtcNow, cancellationToken);
        await EnsureNotBeforeLastAsync(draft.InvoiceDate, cancellationToken);

        var transport = request.Transport;
        var invoice = new SalesInvoice(invoiceId)
        {
            Number = number,
            InvoiceDate = draft.InvoiceDate,
            BillType = request.BillType,
            InvoiceType = draft.InvoiceType,
            CustomerId = draft.Customer?.Id,
            BuyerName = draft.BuyerName,
            BuyerMobile = draft.BuyerMobile,
            BuyerEmail = draft.Customer?.Email,
            BuyerGstin = draft.BuyerGstin,
            BuyerAddress = draft.Customer is { } c ? BillingAddress(c) : null,
            BuyerStateCode = draft.Customer?.StateCode,
            ShipToAddress = request.ShipTo?.Address.Trim(),
            ShipToStateCode = request.ShipTo?.StateCode,
            SellerGstin = draft.Company.Gstin,
            SellerStateCode = draft.Company.StateCode,
            PlaceOfSupplyStateCode = draft.PlaceOfSupply,
            SupplyType = draft.Supply,
            PricesIncludeTax = draft.PricesIncludeTax,
            TaxableTotal = sums.TaxableTotal,
            CgstTotal = sums.Cgst,
            SgstTotal = sums.Sgst,
            IgstTotal = sums.Igst,
            ChargesTotal = sums.ChargesTotal,
            RoundOff = sums.RoundOff,
            GrandTotal = sums.GrandTotal,
            DueDate = SalesInvoiceRules.DueDate(draft.InvoiceDate, request.BillType, draft.Customer?.PaymentTermsDays),
            Notes = request.Notes.TrimToNull(),
            TransporterName = transport?.TransporterName.TrimToNull(),
            TransporterId = transport?.TransporterId.TrimToNull(),
            VehicleNumber = transport?.VehicleNumber.TrimToNull(),
            EwayBillNumber = transport?.EwayBillNumber.TrimToNull(),
            Source = SalesSource.Web,
            DeviceCreatedAt = request.DeviceCreatedAt?.ToUniversalTime(),
        };
        _db.SalesInvoices.Add(invoice);

        var infos = await StockItemNames.ReadAsync(_db, [.. draft.Items.Values], cancellationToken);
        for (var i = 0; i < priced.Lines.Count; i++)
        {
            var line = priced.Lines[i];
            var amount = sums.Lines[i];
            var product = draft.ProductOf(request.Lines[line.Part.RequestLine]);
            var item = draft.Items[product.Id];
            var batch = line.Part.Batch;
            _db.SalesInvoiceLines.Add(new SalesInvoiceLine
            {
                SalesInvoiceId = invoice.Id,
                LineNo = (short)(i + 1),
                RequestLineIndex = (short)line.Part.RequestLine,
                ProductId = product.Id,
                StockItemId = item.Id,
                StockBatchId = batch.Id,
                BatchNumber = batch.Number,
                ExpiryDate = batch.ExpiryDate!.Value,
                Mrp = batch.Mrp,
                ItemName = product.Name,
                HsnCode = product.HsnCode,
                UnitCode = infos[item.Id].UnitCode,
                Quantity = line.Part.Quantity,
                Rate = line.Rate,
                Discount = line.Discount,
                TaxType = product.TaxType,
                Taxable = amount.Amounts.TaxableValue,
                IgstRate = amount.IgstRate,
                CgstRate = amount.CgstRate,
                SgstRate = amount.SgstRate,
                CgstAmount = amount.Amounts.Cgst,
                SgstAmount = amount.Amounts.Sgst,
                IgstAmount = amount.Amounts.Igst,
                LineTotal = amount.Total,
            });
        }

        var charges = request.Charges ?? [];
        for (var i = 0; i < charges.Count; i++)
        {
            var amount = sums.Charges[i];
            _db.SalesInvoiceCharges.Add(new SalesInvoiceCharge
            {
                SalesInvoiceId = invoice.Id,
                LineNo = (short)(i + 1),
                Label = charges[i].Label.Trim(),
                Amount = charges[i].Amount,
                IgstRate = amount.IgstRate,
                CgstRate = amount.CgstRate,
                SgstRate = amount.SgstRate,
                CgstAmount = amount.Amounts.Cgst,
                SgstAmount = amount.Amounts.Sgst,
                IgstAmount = amount.Amounts.Igst,
            });
        }

        await _db.SaveChangesAsync(cancellationToken);
        var dto = await _queries.ToDtoAsync(invoice, cancellationToken);
        await _idempotency.CompleteInTransactionAsync(201, dto, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return dto;
    }

    /// <summary>TS-030 step 7: on the invoice date only; the stock returns to the same batches and the number stays used.</summary>
    public async Task<SalesInvoiceDto> CancelAsync(Guid salesInvoiceId, CancelSalesInvoiceRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            if (!await _db.LockSalesInvoiceAsync(CompanyId, salesInvoiceId, cancellationToken))
            {
                throw new NotFoundException();
            }
        }
        catch (DbException ex) when (ex.SqlState == LockNotAvailable)
        {
            throw new ConflictException(StockProblemCodes.StockBusy, "The invoice is being changed by another request. Try again.")
            {
                RetryAfterSeconds = 1,
            };
        }

        var invoice = await _db.SalesInvoices.FirstAsync(i => i.Id == salesInvoiceId, cancellationToken);
        var today = await CompanyCalendar.TodayAsync(_db, CompanyId, _clock.UtcNow, cancellationToken);
        // shortcut(BE-085): no receipt or credit note exists yet; upgrade with WB-2.2.3 and WB-2.2.4 to refuse an invoice that has one.
        if (SalesInvoiceRules.CancelRefusal(invoice.Status, invoice.InvoiceDate, today) is { } refusal)
        {
            throw new BusinessRuleException(SalesProblemCodes.InvoiceNotCancellable, refusal);
        }

        RowVersion.Ensure(invoice, request.Version);
        var lines = await _db.SalesInvoiceLines.AsNoTracking().Where(l => l.SalesInvoiceId == invoice.Id).OrderBy(l => l.LineNo)
            .ToListAsync(cancellationToken);
        await _stock.PostAsync(
            new StockPostingRequest(MovementSource.Return, [.. lines.Select(l => (StockLine)new IncreaseLine(l.StockItemId, l.StockBatchId, l.Quantity))])
            {
                SourceType = CancelSourceType,
                SourceId = invoice.Id,
                Reason = request.Reason.Trim(),
            },
            cancellationToken);
        invoice.Cancel(request.Reason.Trim(), _request.UserId, _clock.UtcNow);
        await _db.SaveChangesAsync(cancellationToken);
        var dto = await _queries.ToDtoAsync(invoice, cancellationToken);
        await _idempotency.CompleteInTransactionAsync(200, dto, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return dto;
    }

    /// <summary>Request lines with a chosen batch first, so that FEFO lines cannot use up what was chosen.</summary>
    private static List<int> AllocationOrder(SalesInvoiceRequest request) =>
        [.. Enumerable.Range(0, request.Lines.Count).OrderBy(i => request.Lines[i].BatchId is null)];

    private static string? BillingAddress(Customer c)
    {
        var text = string.Join(", ", new[] { c.BillingLine1, c.BillingLine2, c.BillingCity, c.BillingPincode }.Where(p => p is not null));
        return text.Length == 0 ? null : text[..Math.Min(text.Length, SalesInvoiceRules.MaxAddressLength)];
    }

    private static bool IsWithinMrp(PricedLine line, Draft draft)
    {
        var product = draft.Products[line.ProductId];
        return MrpRule.IsAllowed(line.Rate, product.IgstRate, product.TaxType, draft.PricesIncludeTax, line.Part.Batch.Mrp);
    }

    private static string AboveMrp(PricedLine line, Draft draft) => string.Create(
        CultureInfo.InvariantCulture,
        $"The price of {draft.Products[line.ProductId].Name} with GST is above the MRP {line.Part.Batch.Mrp:0.00} of batch {line.Part.Batch.Number}.");

    /// <summary>
    /// The rate of each part (OQ-72), the discount shared over the parts of a request line, and the money of the whole invoice.
    /// </summary>
    private static Priced Price(SalesInvoiceRequest request, Draft draft, IReadOnlyList<Part> parts)
    {
        var lines = new PricedLine[parts.Count];
        foreach (var group in parts.Select((part, index) => (part, index)).GroupBy(p => p.part.RequestLine))
        {
            var input = request.Lines[group.Key];
            var product = draft.ProductOf(input);
            var rates = group
                .Select(p => input.Rate
                    ?? (request.BillType == BillType.Wholesale ? product.WholesalePrice : null)
                    ?? p.part.Batch.SellingPrice)
                .ToList();
            var gross = group.Select((p, i) => SalesTotals.Gross(p.part.Quantity, rates[i])).ToList();
            var discount = input.Discount ?? 0;
            if (discount > gross.Sum())
            {
                throw new ValidationFailedException($"lines[{group.Key}].discount", "The discount cannot be more than quantity x rate.");
            }

            var shares = SalesTotals.SplitDiscount(discount, gross);
            var n = 0;
            foreach (var (part, index) in group)
            {
                lines[index] = new PricedLine(part, product.Id, rates[n], shares[n]);
                n++;
            }
        }

        var sums = SalesTotals.Calculate(
            [.. lines.Select(l => new SalesLineInput(
                l.Part.Quantity, l.Rate, l.Discount, draft.Products[l.ProductId].IgstRate, draft.Products[l.ProductId].TaxType))],
            [.. (request.Charges ?? []).Select(c => new SalesChargeInput(c.Amount, c.IgstRate))],
            draft.PricesIncludeTax,
            draft.Supply);
        return new Priced(lines, sums);
    }

    /// <summary>Steps 5a to 5d: the references checked, the buyer, the place of supply and the invoice type.</summary>
    private async Task<Draft> DraftAsync(SalesInvoiceRequest request, CancellationToken cancellationToken)
    {
        var today = await CompanyCalendar.TodayAsync(_db, CompanyId, _clock.UtcNow, cancellationToken);
        var invoiceDate = request.InvoiceDate ?? today;
        if (invoiceDate > today)
        {
            throw new ValidationFailedException("invoiceDate", "The invoice date cannot be in the future.");
        }

        if (invoiceDate < SalesInvoiceRules.FirstInvoiceDate)
        {
            throw new ValidationFailedException("invoiceDate", "The invoice date cannot be before GST began on 1 July 2017.");
        }

        if (request.Payment is not null && request.BillType != BillType.Cash)
        {
            throw new ValidationFailedException(SalesProblemCodes.PaymentNotAllowed, "payment", "A payment is taken on a cash bill only.");
        }

        Customer? customer = null;
        if (request.CustomerId is { } customerId)
        {
            customer = await _db.Customers.AsNoTracking().FirstOrDefaultAsync(c => c.Id == customerId, cancellationToken)
                ?? throw new NotFoundException();
            if (!customer.Active)
            {
                throw new BusinessRuleException(SalesProblemCodes.CustomerInactive, "The customer is inactive.");
            }
        }
        else if (!SalesInvoiceRules.AllowsWalkIn(request.BillType))
        {
            throw new BusinessRuleException(SalesProblemCodes.CustomerRequired, "Choose a customer for this bill type.");
        }

        var productIds = request.Lines.Select(l => l.ProductId!.Value).Distinct().ToList();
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
            var product = products[request.Lines[i].ProductId!.Value];
            if (!product.Active || !items.ContainsKey(product.Id))
            {
                throw new BusinessRuleException(SalesProblemCodes.ProductNotSellable, $"{product.Name} cannot be sold.")
                {
                    Extensions = new Dictionary<string, object> { ["lineIndex"] = i },
                };
            }
        }

        var infos = await StockItemNames.ReadAsync(_db, [.. items.Values], cancellationToken);
        for (var i = 0; i < request.Lines.Count; i++)
        {
            NewHoldings.EnsureQuantity(request.Lines[i].Quantity, infos[items[request.Lines[i].ProductId!.Value].Id], $"lines[{i}].quantity");
        }

        if (request.Charges is { Count: > 0 } charges)
        {
            await PurchaseRates.EnsureKnownAsync(_db, charges.Select(c => c.IgstRate), cancellationToken);
        }

        var company = await _db.Companies.AsNoTracking().FirstAsync(c => c.Id == CompanyId, cancellationToken);
        var gstin = Gstin.Parse(request.BuyerGstin, out _)?.Value ?? customer?.Gstin;
        var (place, source) = SalesPlaceOfSupply.Choose(
            request.PlaceOfSupplyStateCode,
            request.ShipTo?.StateCode,
            Gstin.Parse(gstin, out _)?.StateCode,
            customer?.StateCode,
            company.StateCode);
        var suggested = InvoiceTypeRule.Suggest(gstin);
        var type = request.InvoiceType ?? suggested;
        if (!InvoiceTypeRule.IsAllowed(type, gstin))
        {
            throw new BusinessRuleException(SalesProblemCodes.B2bNeedsGstin, "A B2B invoice needs the buyer's GSTIN.");
        }

        var inclusive = await _db.CompanyTaxDefaults.AsNoTracking().Select(d => d.PricesIncludeTax).FirstOrDefaultAsync(cancellationToken);
        return new Draft(
            today,
            invoiceDate,
            company,
            customer,
            customer?.Name ?? request.WalkIn?.Name.TrimToNull() ?? SalesInvoiceRules.WalkInName,
            customer?.Mobile ?? CustomerService.Mobile(request.WalkIn?.Mobile),
            gstin,
            place,
            source,
            PlaceOfSupply.Decide(company.StateCode, place),
            suggested,
            type,
            inclusive,
            products,
            items);
    }

    /// <summary>OQ-66: numbers and dates of a financial year run in the same order.</summary>
    private async Task EnsureNotBeforeLastAsync(DateOnly invoiceDate, CancellationToken cancellationToken)
    {
        var from = InvoiceNumber.FinancialYearStart(invoiceDate);
        var to = from.AddYears(1);
        if (await _db.SalesInvoices.AnyAsync(i => i.InvoiceDate > invoiceDate && i.InvoiceDate >= from && i.InvoiceDate < to, cancellationToken))
        {
            throw new BusinessRuleException(SalesProblemCodes.InvoiceDateBeforeLast, "The invoice date is before the date of the last invoice.");
        }
    }

    /// <summary>The FEFO split of each line as the engine would take it, on a read without locks.</summary>
    private async Task<List<Part>> PreviewPartsAsync(
        SalesInvoiceRequest request, Draft draft, List<SalesPreviewProblemDto> problems, CancellationToken cancellationToken)
    {
        var parts = new List<Part>();
        var held = new Dictionary<Guid, List<StockBatch>>();
        var taken = new Dictionary<Guid, decimal>();
        var infos = await StockItemNames.ReadAsync(_db, [.. draft.Items.Values], cancellationToken);
        foreach (var i in AllocationOrder(request))
        {
            var line = request.Lines[i];
            var item = draft.ItemOf(line);
            if (!held.TryGetValue(item.Id, out var batches))
            {
                held[item.Id] = batches =
                    [.. (await StockPostingService.AvailableHoldingsAsync(_db, item, tracked: false, cancellationToken)).Cast<StockBatch>()];
            }

            if (line.BatchId is { } pinned)
            {
                var batch = batches.FirstOrDefault(b => b.Id == pinned)
                    ?? (StockBatch?)await StockPostingService.FindHoldingAsync(_db, item, pinned, tracked: false, cancellationToken)
                    ?? throw new NotFoundException();
                if (FefoAllocator.IsExpired(batch.ExpiryDate, draft.Today))
                {
                    problems.Add(new SalesPreviewProblemDto(i, SalesPreviewProblemCode.BatchExpired, $"Batch {batch.Number} has expired and cannot be sold."));
                    continue;
                }
            }

            var allocation = FefoAllocator.Allocate(
                batches.Select(b => b.ToFefo() with { Quantity = b.QtyOnHand - taken.GetValueOrDefault(b.Id) }),
                line.Quantity,
                line.BatchId,
                draft.Today);
            if (!allocation.Sufficient)
            {
                var message = StockPostingService.Insufficient(infos[item.Id], allocation.Available, line.Quantity).Message;
                problems.Add(new SalesPreviewProblemDto(i, SalesPreviewProblemCode.InsufficientStock, message) { Available = allocation.Available });
                continue;
            }

            foreach (var (holdingId, quantity) in allocation.Lines)
            {
                taken[holdingId] = taken.GetValueOrDefault(holdingId) + quantity;
                parts.Add(new Part(i, batches.Single(b => b.Id == holdingId), quantity));
            }
        }

        return [.. parts.OrderBy(p => p.RequestLine)];
    }

    private async Task<List<decimal>> GstRatesAsync(CancellationToken cancellationToken)
    {
        var systemId = await _db.CompanyTaxDefaults.AsNoTracking().Select(d => (Guid?)d.TaxSystemId).FirstOrDefaultAsync(cancellationToken)
            ?? await _db.TaxSystems.Where(s => s.Code == TaxSystem.IndiaGst).Select(s => s.Id).SingleAsync(cancellationToken);
        return await _db.TaxRates.AsNoTracking().Where(r => r.TaxSystemId == systemId).Select(r => r.Rate).Distinct().OrderBy(r => r)
            .ToListAsync(cancellationToken);
    }

    /// <summary>A quantity of one batch for one request line.</summary>
    private sealed record Part(int RequestLine, StockBatch Batch, decimal Quantity);

    private sealed record PricedLine(Part Part, Guid ProductId, decimal Rate, decimal Discount);

    private sealed record Priced(IReadOnlyList<PricedLine> Lines, SalesSums Sums);

    private sealed record Draft(
        DateOnly Today,
        DateOnly InvoiceDate,
        Company Company,
        Customer? Customer,
        string BuyerName,
        string? BuyerMobile,
        string? BuyerGstin,
        string PlaceOfSupply,
        PlaceOfSupplySource PlaceOfSupplySource,
        SupplyType Supply,
        InvoiceType Suggested,
        InvoiceType InvoiceType,
        bool PricesIncludeTax,
        Dictionary<Guid, Product> Products,
        Dictionary<Guid, StockItem> Items)
    {
        public Product ProductOf(SalesLineRequest line) => Products[line.ProductId!.Value];

        public StockItem ItemOf(SalesLineRequest line) => Items[line.ProductId!.Value];
    }
}
