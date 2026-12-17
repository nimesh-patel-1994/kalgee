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

        // shortcut(BE-085): nothing is paid before receipts exist; upgrade with WB-2.2.3 to use the outstanding amount for open and paid.
        rows = (query.Status?.TrimToNull() ?? "all") switch
        {
            "all" => rows,
            "issued" => rows.Where(i => i.Status == SalesInvoiceStatus.Issued),
            "cancelled" => rows.Where(i => i.Status == SalesInvoiceStatus.Cancelled),
            "open" => rows.Where(i => i.Status == SalesInvoiceStatus.Issued && i.GrandTotal > 0),
            "paid" => rows.Where(i => i.Status == SalesInvoiceStatus.Issued && i.GrandTotal <= 0),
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
        return PageResult<SalesInvoiceSummaryDto>.From(
            [.. invoices.Select(i => new SalesInvoiceSummaryDto(
                i.Id, i.Number, i.InvoiceDate, i.BillType, i.InvoiceType, i.Status, i.BuyerName, i.GrandTotal, i.Version)
            {
                CustomerId = i.CustomerId,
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
            DueDate = invoice.DueDate,
            Source = invoice.Source,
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
