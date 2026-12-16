using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Domain.Purchasing;
using Kalgee.Domain.Tax;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Purchasing;

/// <summary>A party printed on the bill: the company or the supplier, as they were when the bill was saved or are now (company).</summary>
public sealed record PrintParty(string Name, string? Gstin, string Address, string StateName);

/// <summary>Everything the printed bill shows, read from the stored bill (TS-028 step 7).</summary>
public sealed record PurchaseBillPrint(PurchaseBillDto Bill, PrintParty Company, PrintParty Supplier, string AmountInWords);

/// <summary>Draws the A4 PDF of an entered purchase bill from what the bill itself stores (TS-028 step 7, SEC-BE-025).</summary>
public interface IPurchaseBillPdfRenderer
{
    byte[] Render(PurchaseBillPrint print);
}

#pragma warning disable CA1819 // the bytes of a rendered file
public sealed record PurchaseBillPdfFile(byte[] Content, string FileName);
#pragma warning restore CA1819

/// <summary>
/// The bill as a PDF, built in memory from stored values only: supplier, item and company text goes in as plain text and the file
/// name is made of the bill number alone (SEC-BE-025).
/// </summary>
public sealed class PurchaseBillPdfService
{
    private readonly IAppDbContext _db;
    private readonly RequestContext _request;
    private readonly PurchaseBillQueryService _bills;
    private readonly IPurchaseBillPdfRenderer _renderer;

    public PurchaseBillPdfService(IAppDbContext db, RequestContext request, PurchaseBillQueryService bills, IPurchaseBillPdfRenderer renderer)
    {
        _db = db;
        _request = request;
        _bills = bills;
        _renderer = renderer;
    }

    public async Task<PurchaseBillPdfFile> GetAsync(Guid purchaseBillId, CancellationToken cancellationToken)
    {
        var companyId = _request.CompanyId ?? throw new ForbiddenException();
        var bill = await _bills.GetAsync(purchaseBillId, cancellationToken);
        var company = await _db.Companies.AsNoTracking().FirstAsync(c => c.Id == companyId, cancellationToken);
        // shortcut(BE-080): supplier name and address are read live, only GSTIN and state are snapshotted on the bill; upgrade when a bill must reprint unchanged after a supplier edit.
        var supplier = await _db.Suppliers.AsNoTracking().FirstAsync(s => s.Id == bill.SupplierId, cancellationToken);
        var print = new PurchaseBillPrint(
            bill,
            new PrintParty(
                company.Name,
                company.Gstin,
                string.Join(", ", new[] { company.AddressLine1, company.AddressLine2, company.City, company.Pincode }.Where(x => !string.IsNullOrWhiteSpace(x))),
                StateName(company.StateCode)),
            new PrintParty(
                supplier.Name,
                bill.SupplierGstin,
                string.Join(", ", new[] { supplier.AddressLine1, supplier.AddressLine2, supplier.City, supplier.Pincode }.Where(x => !string.IsNullOrWhiteSpace(x))),
                StateName(bill.SupplierStateCode)),
            AmountInWords.Rupees(bill.GrandTotal));
        return new PurchaseBillPdfFile(_renderer.Render(print), bill.Number.Replace('/', '-') + ".pdf");
    }

    private static string StateName(string code) => GstStates.All.FirstOrDefault(s => s.Code == code)?.Name ?? code;
}
