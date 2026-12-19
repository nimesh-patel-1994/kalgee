using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Application.Common.Paging;
using Kalgee.Application.Purchasing;
using Kalgee.Application.Stock;
using Kalgee.Domain.Purchasing;
using Kalgee.Domain.Sales;
using Kalgee.Domain.Tax;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Sales;

/// <summary>Reads of sales invoices (TS-030 step 8); every value comes from what was stored, nothing is computed again.</summary>
public sealed class SalesInvoiceQueryService
{
    private readonly IAppDbContext _db;

    public SalesInvoiceQueryService(IAppDbContext db)
    {
        _db = db;
    }

    /// <summary>TS-030.Q2. Indexes: <c>ix_sales_invoices_company_date</c>, <c>ix_sales_invoices_company_customer_date</c>.</summary>
    public async Task<PageResult<SalesInvoiceSummaryDto>> ListAsync(SalesInvoiceQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var page = PageRequest.Create(query.Page, query.PageSize);
        var rows = _db.SalesInvoices.AsNoTracking();
        if (query.CustomerId is { } customerId)
        {
            rows = rows.Where(i => i.CustomerId == customerId);
        }

        if (ContractEnums.Parse<BillType>(query.BillType, "billType") is { } billType)
        {
            rows = rows.Where(i => i.BillType == billType);
        }

        if (ContractEnums.Parse<InvoiceType>(query.InvoiceType, "invoiceType") is { } invoiceType)
        {
            rows = rows.Where(i => i.InvoiceType == invoiceType);
        }

        if (query.FromDate is { } from)
        {
            rows = rows.Where(i => i.InvoiceDate >= from);
        }

        if (query.ToDate is { } to)
        {
            rows = rows.Where(i => i.InvoiceDate <= to);
        }

        rows = (query.Status?.TrimToNull() ?? "all") switch
        {
            "all" => rows,
            "issued" => rows.Where(i => i.Status == SalesInvoiceStatus.Issued),
            "cancelled" => rows.Where(i => i.Status == SalesInvoiceStatus.Cancelled),
            "open" => rows.Where(i => i.Status == SalesInvoiceStatus.Issued
                && i.GrandTotal > (_db.ReceiptAllocations.Where(a => a.SalesInvoiceId == i.Id).Sum(a => (decimal?)a.Amount) ?? 0)
                    + (_db.CreditNotes.Where(n => n.SalesInvoiceId == i.Id).Sum(n => (decimal?)n.GrandTotal) ?? 0)),
            "paid" => rows.Where(i => i.Status == SalesInvoiceStatus.Issued
                && i.GrandTotal <= (_db.ReceiptAllocations.Where(a => a.SalesInvoiceId == i.Id).Sum(a => (decimal?)a.Amount) ?? 0)
                    + (_db.CreditNotes.Where(n => n.SalesInvoiceId == i.Id).Sum(n => (decimal?)n.GrandTotal) ?? 0)),
            _ => throw new ValidationFailedException("status", "status must be one of: all, issued, cancelled, open, paid."),
        };

        if (query.Q?.TrimToNull() is { } q)
        {
            var upper = q.ToUpperInvariant();
#pragma warning disable CA1304, CA1311, CA1862 // Translated to lower() in the database.
            var lower = q.ToLower();
            rows = rows.Where(i => i.Number.Contains(upper) || i.BuyerName.ToLower().Contains(lower));
#pragma warning restore CA1304, CA1311, CA1862
        }

        var ordered = (query.Sort?.TrimToNull() ?? "-invoiceDate") switch
        {
            "-invoiceDate" => rows.OrderByDescending(i => i.InvoiceDate).ThenByDescending(i => i.Id),
            "invoiceDate" => rows.OrderBy(i => i.InvoiceDate).ThenBy(i => i.Id),
            "-grandTotal" => rows.OrderByDescending(i => i.GrandTotal).ThenByDescending(i => i.Id),
            _ => throw new ValidationFailedException("sort", "sort must be one of: -invoiceDate, invoiceDate, -grandTotal."),
        };
        var total = await rows.LongCountAsync(cancellationToken);
        var invoices = await ordered.Skip(page.Skip).Take(page.PageSize).ToListAsync(cancellationToken);
        var allocated = await ReceivableBalances.AllocatedAsync(_db, [.. invoices.Select(i => i.Id)], cancellationToken);
        var credited = await ReceivableBalances.CreditedAsync(_db, [.. invoices.Select(i => i.Id)], cancellationToken);
        return PageResult<SalesInvoiceSummaryDto>.From(
            [.. invoices.Select(i => new SalesInvoiceSummaryDto(
                i.Id, i.Number, i.InvoiceDate, i.BillType, i.InvoiceType, i.Status, i.BuyerName, i.GrandTotal, i.Version)
            {
                CustomerId = i.CustomerId,
                Outstanding = OutstandingOf(i, allocated.GetValueOrDefault(i.Id), credited.GetValueOrDefault(i.Id)),
                DueDate = i.DueDate,
                Source = i.Source,
            })],
            page,
            total);
    }

    public async Task<SalesInvoiceDto> GetAsync(Guid salesInvoiceId, CancellationToken cancellationToken)
    {
        var invoice = await _db.SalesInvoices.AsNoTracking().FirstOrDefaultAsync(i => i.Id == salesInvoiceId, cancellationToken)
            ?? throw new NotFoundException();
        return await ToDtoAsync(invoice, cancellationToken);
    }

    /// <summary>What the invoice still owes; a cancelled invoice owes nothing.</summary>
    private static decimal OutstandingOf(SalesInvoice invoice, decimal allocated, decimal credited) =>
        invoice.Status == SalesInvoiceStatus.Cancelled ? 0 : CustomerBalance.InvoiceOutstanding(invoice.GrandTotal, allocated, credited);

    internal static LineTaxDto Tax(SalesAmount a) =>
        new(a.IgstRate, a.CgstRate, a.SgstRate, a.Amounts.Cgst, a.Amounts.Sgst, a.Amounts.Igst);

    internal async Task<SalesInvoiceDto> ToDtoAsync(SalesInvoice invoice, CancellationToken cancellationToken)
    {
        var lines = await _db.SalesInvoiceLines.AsNoTracking().Where(l => l.SalesInvoiceId == invoice.Id).OrderBy(l => l.LineNo)
            .ToListAsync(cancellationToken);
        var charges = await _db.SalesInvoiceCharges.AsNoTracking().Where(c => c.SalesInvoiceId == invoice.Id).OrderBy(c => c.LineNo)
            .ToListAsync(cancellationToken);
        // The seller's GSTIN and state are the invoice's own; name, address and contact are the company's of today.
        var company = await _db.Companies.AsNoTracking().FirstAsync(c => c.Id == invoice.CompanyId, cancellationToken);
        // The receipts of a cancelled invoice are void with it, so they are not shown as paid.
        List<SalesReceiptRefDto> receipts = invoice.Status == SalesInvoiceStatus.Cancelled
            ? []
            : await (from a in _db.ReceiptAllocations.AsNoTracking()
                     join r in _db.CustomerReceipts.AsNoTracking() on a.CustomerReceiptId equals r.Id
                     where a.SalesInvoiceId == invoice.Id
                     orderby r.ReceivedOn, a.AllocatedAt, a.Id
                     select new SalesReceiptRefDto(r.Id, r.Number, a.Amount, r.Mode, r.ReceivedOn)).ToListAsync(cancellationToken);
        var paid = receipts.Sum(r => r.Amount);
        var creditNotes = await _db.CreditNotes.AsNoTracking().Where(n => n.SalesInvoiceId == invoice.Id).OrderBy(n => n.NoteDate).ThenBy(n => n.Id)
            .Select(n => new SalesCreditNoteRefDto(n.Id, n.Number, n.GrandTotal)).ToListAsync(cancellationToken);
        var credited = creditNotes.Sum(n => n.GrandTotal);

        return new SalesInvoiceDto(
            invoice.Id, invoice.Number, invoice.InvoiceDate, invoice.BillType, invoice.InvoiceType, invoice.Status, invoice.BuyerName,
            invoice.GrandTotal, invoice.Version,
            Seller: new SalesPartyDto(company.Name)
            {
                Gstin = invoice.SellerGstin,
                Mobile = company.ContactPhone,
                Email = company.ContactEmail,
                Address = string.Join(", ", new[] { company.AddressLine1, company.AddressLine2, company.City, company.Pincode }.Where(p => !string.IsNullOrEmpty(p))),
                StateCode = invoice.SellerStateCode,
                StateName = StateName(invoice.SellerStateCode),
            },
            Buyer: new SalesPartyDto(invoice.BuyerName)
            {
                Gstin = invoice.BuyerGstin,
                Mobile = invoice.BuyerMobile,
                Email = invoice.BuyerEmail,
                Address = invoice.BuyerAddress,
                StateCode = invoice.BuyerStateCode,
                StateName = StateName(invoice.BuyerStateCode),
            },
            invoice.PlaceOfSupplyStateCode,
            invoice.SupplyType,
            invoice.PricesIncludeTax,
            [.. lines.Select(l => new SalesInvoiceLineDto(
                l.Id, l.RequestLineIndex, l.ProductId, l.ItemName, l.HsnCode, l.UnitCode, l.StockBatchId, l.BatchNumber, l.ExpiryDate,
                l.Mrp, l.Quantity, l.Rate, l.Discount, l.TaxType, l.Taxable,
                new LineTaxDto(l.IgstRate, l.CgstRate, l.SgstRate, l.CgstAmount, l.SgstAmount, l.IgstAmount), l.LineTotal, l.ReturnedQty)
            {
                DeliveryChallanLineId = l.DeliveryChallanLineId,
            })],
            [.. charges.Select(c => new SalesInvoiceChargeDto(
                c.Label, c.Amount, new LineTaxDto(c.IgstRate, c.CgstRate, c.SgstRate, c.CgstAmount, c.SgstAmount, c.IgstAmount)))],
            invoice.TaxableTotal,
            invoice.CgstTotal,
            invoice.SgstTotal,
            invoice.IgstTotal,
            invoice.ChargesTotal,
            invoice.RoundOff,
            invoice.CreatedAt)
        {
            CustomerId = invoice.CustomerId,
            Outstanding = OutstandingOf(invoice, paid, credited),
            DueDate = invoice.DueDate,
            Source = invoice.Source,
            PaidAmount = paid,
            CreditNoteTotal = credited,
            Receipts = receipts,
            CreditNotes = creditNotes,
            ShipTo = invoice.ShipToStateCode is null
                ? null
                : new SalesPartyDto(invoice.BuyerName)
                {
                    Address = invoice.ShipToAddress,
                    StateCode = invoice.ShipToStateCode,
                    StateName = StateName(invoice.ShipToStateCode),
                },
            PlaceOfSupplyStateName = StateName(invoice.PlaceOfSupplyStateCode),
            AmountInWords = AmountInWords.Rupees(invoice.GrandTotal),
            Notes = invoice.Notes,
            Transport = new TransportDetailsDto
            {
                TransporterName = invoice.TransporterName,
                TransporterId = invoice.TransporterId,
                VehicleNumber = invoice.VehicleNumber,
                EwayBillNumber = invoice.EwayBillNumber,
            },
            EInvoice = new EInvoiceDto(invoice.Irn, invoice.AckNumber, invoice.AckDate),
            DeliveryChallanId = invoice.DeliveryChallanId,
            DeviceCreatedAt = invoice.DeviceCreatedAt,
            ProvisionalNumber = invoice.ProvisionalNumber,
            CancelledAt = invoice.CancelledAt,
            CancelReason = invoice.CancelReason,
        };
    }

    private static string? StateName(string? code) => GstStates.All.FirstOrDefault(s => s.Code == code)?.Name;
}
