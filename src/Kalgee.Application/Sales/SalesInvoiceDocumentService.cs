using System.Globalization;
using System.Security.Cryptography;

using Kalgee.Application.Audit;
using Kalgee.Application.Auth;
using Kalgee.Application.Barcodes;
using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Application.CompanySetup;
using Kalgee.Application.Files;
using Kalgee.Application.Secrets;
using Kalgee.Domain.CompanySetup;
using Kalgee.Domain.Products;
using Kalgee.Domain.Purchasing;
using Kalgee.Domain.Sales;
using Kalgee.Domain.Tax;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Sales;

/// <summary>The bank details printed on an invoice; the account number lives only as long as the render.</summary>
public sealed record PrintBank(string BankName, string? Branch, string? Ifsc, string? AccountHolder, string AccountNumber);

#pragma warning disable CA1819 // the bytes of pictures and rendered files
/// <summary>Everything a printed sales invoice shows: the stored invoice, and the branding as it is at render time (TS-031 step 2).</summary>
public sealed record SalesDocumentModel(SalesInvoiceDto Invoice)
{
    public string? FssaiLicence { get; init; }

    public byte[]? Logo { get; init; }

    public string? Terms { get; init; }

    public PrintBank? Bank { get; init; }

    public byte[]? UpiQr { get; init; }

    /// <summary>Set when the document is a credit note: the invoice it is against and why (TS-033 step 1).</summary>
    public CreditNoteHeading? CreditNote { get; init; }
}

/// <summary>What a printed credit note says about the invoice it is against.</summary>
public sealed record CreditNoteHeading(string AgainstNumber, DateOnly AgainstDate, string Reason);

/// <summary>Everything a printed delivery challan shows (TS-033 step 4): no tax, the seller and the consignee.</summary>
public sealed record ChallanDocumentModel(DeliveryChallanDto Challan, SalesPartyDto Seller, SalesPartyDto Consignee)
{
    public string? FssaiLicence { get; init; }

    public byte[]? Logo { get; init; }
}

public sealed record SalesDocumentFile(byte[] Content, string FileName);
#pragma warning restore CA1819

/// <summary>Draws the GST invoice, the credit note and the delivery challan as an A4 page or an 80 mm roll (TS-031 step 5, TS-033).</summary>
public interface ISalesDocumentRenderer
{
    byte[] Render(SalesDocumentModel model, InvoiceTemplate format);

    byte[] RenderChallan(ChallanDocumentModel model, InvoiceTemplate format);
}

/// <summary>
/// The invoice PDF, built in memory from stored values (TS-031, SEC-BE-027). It runs inside the tenant of the request, also for a
/// shared link, where <see cref="SharedInvoiceService"/> sets the tenant first.
/// </summary>
public sealed class SalesInvoiceDocumentService
{
    public const string SecretPurpose = "invoice-pdf";

    private const int QrScale = 4;

    private readonly IAppDbContext _db;
    private readonly RequestContext _request;
    private readonly SalesInvoiceQueryService _invoices;
    private readonly FileService _files;
    private readonly ISecretStore _secrets;
    private readonly IAuditWriter _events;
    private readonly IBarcodeRenderer _barcodes;
    private readonly ISalesDocumentRenderer _renderer;
    private readonly CreditNoteQueryService _creditNotes;
    private readonly DeliveryChallanQueryService _challans;

    public SalesInvoiceDocumentService(
        IAppDbContext db,
        RequestContext request,
        SalesInvoiceQueryService invoices,
        FileService files,
        ISecretStore secrets,
        IAuditWriter events,
        IBarcodeRenderer barcodes,
        ISalesDocumentRenderer renderer,
        CreditNoteQueryService creditNotes,
        DeliveryChallanQueryService challans)
    {
        _creditNotes = creditNotes;
        _challans = challans;
        _db = db;
        _request = request;
        _invoices = invoices;
        _files = files;
        _secrets = secrets;
        _events = events;
        _barcodes = barcodes;
        _renderer = renderer;
    }

    /// <summary><c>a4</c> or <c>thermal</c>; null is the company's own template; anything else is a 400.</summary>
    public static InvoiceTemplate? ParseFormat(string? format) => format switch
    {
        null or "" => null,
        "a4" => InvoiceTemplate.Standard,
        "thermal" => InvoiceTemplate.Thermal,
        _ => throw new ValidationFailedException("format", "format must be a4 or thermal."),
    };

    public async Task<SalesDocumentFile> GetPdfAsync(Guid salesInvoiceId, InvoiceTemplate? format, CancellationToken cancellationToken)
    {
        var companyId = _request.CompanyId ?? throw new ForbiddenException();
        var invoice = await _invoices.GetAsync(salesInvoiceId, cancellationToken);
        var settings = await _db.CompanySettings.AsNoTracking().FirstOrDefaultAsync(cancellationToken) ?? new CompanySettings();
        var company = await _db.Companies.AsNoTracking().FirstAsync(c => c.Id == companyId, cancellationToken);
        var model = new SalesDocumentModel(invoice)
        {
            FssaiLicence = settings.FssaiLicenceNumber,
            Terms = settings.InvoiceTerms,
            Logo = company.LogoFileId is { } logoId ? await LogoAsync(logoId, cancellationToken) : null,
            Bank = await BankAsync(companyId, settings, cancellationToken),
            UpiQr = UpiQr(settings.UpiId, company.Name, invoice),
        };
        return new SalesDocumentFile(
            _renderer.Render(model, format ?? settings.InvoiceTemplate),
            invoice.Number.Replace('/', '-') + ".pdf");
    }

    /// <summary>
    /// The credit note as a printed document (TS-033 step 1): the model of the invoice with the note's lines and totals, titled "Credit
    /// Note" and "Against invoice N dated D", with no QR code, bank details or transport.
    /// </summary>
    public async Task<SalesDocumentFile> GetCreditNotePdfAsync(Guid creditNoteId, InvoiceTemplate? format, CancellationToken cancellationToken)
    {
        var companyId = _request.CompanyId ?? throw new ForbiddenException();
        var note = await _creditNotes.GetAsync(creditNoteId, cancellationToken);
        var invoice = await _invoices.GetAsync(note.SalesInvoiceId, cancellationToken);
        var settings = await _db.CompanySettings.AsNoTracking().FirstOrDefaultAsync(cancellationToken) ?? new CompanySettings();
        var company = await _db.Companies.AsNoTracking().FirstAsync(c => c.Id == companyId, cancellationToken);
        var lines = note.Lines.Select(l =>
        {
            var line = invoice.Lines.Single(x => x.Id == l.SalesInvoiceLineId);
            return line with
            {
                Quantity = l.Quantity,
                Rate = Math.Round(l.Taxable / l.Quantity, 4, MidpointRounding.AwayFromZero),
                Discount = 0,
                Taxable = l.Taxable,
                Tax = l.Tax,
                LineTotal = l.Taxable + l.Tax.CgstAmount + l.Tax.SgstAmount + l.Tax.IgstAmount,
                ReturnedQty = 0,
            };
        }).ToList();
        var printed = invoice with
        {
            Number = note.Number,
            InvoiceDate = note.NoteDate,
            Status = SalesInvoiceStatus.Issued,
            InvoiceType = note.InvoiceType,
            GrandTotal = note.GrandTotal,
            Lines = lines,
            Charges = [],
            TaxableTotal = note.TaxableTotal,
            CgstTotal = note.CgstTotal,
            SgstTotal = note.SgstTotal,
            IgstTotal = note.IgstTotal,
            ChargesTotal = 0,
            RoundOff = note.RoundOff,
            AmountInWords = AmountInWords.Rupees(note.GrandTotal),
            Notes = null,
            Transport = new TransportDetailsDto(),
            EInvoice = new EInvoiceDto(null, null, null),
        };
        var model = new SalesDocumentModel(printed)
        {
            FssaiLicence = settings.FssaiLicenceNumber,
            Logo = company.LogoFileId is { } logoId ? await LogoAsync(logoId, cancellationToken) : null,
            CreditNote = new CreditNoteHeading(invoice.Number, invoice.InvoiceDate, note.Reason),
        };
        return new SalesDocumentFile(_renderer.Render(model, format ?? settings.InvoiceTemplate), note.Number.Replace('/', '-') + ".pdf");
    }

    /// <summary>The delivery challan as a printed document (TS-033 step 4): no tax columns, the purpose, "Not a tax invoice".</summary>
    public async Task<SalesDocumentFile> GetChallanPdfAsync(Guid deliveryChallanId, InvoiceTemplate? format, CancellationToken cancellationToken)
    {
        var companyId = _request.CompanyId ?? throw new ForbiddenException();
        var challan = await _challans.GetAsync(deliveryChallanId, cancellationToken);
        var settings = await _db.CompanySettings.AsNoTracking().FirstOrDefaultAsync(cancellationToken) ?? new CompanySettings();
        var company = await _db.Companies.AsNoTracking().FirstAsync(c => c.Id == companyId, cancellationToken);
        var seller = new SalesPartyDto(company.Name)
        {
            Gstin = company.Gstin,
            Mobile = company.ContactPhone,
            Email = company.ContactEmail,
            Address = string.Join(", ", new[] { company.AddressLine1, company.AddressLine2, company.City, company.Pincode }.Where(p => !string.IsNullOrEmpty(p))),
            StateCode = company.StateCode,
            StateName = GstStates.All.FirstOrDefault(s => s.Code == company.StateCode)?.Name,
        };
        var consignee = new SalesPartyDto(challan.ConsigneeName) { Address = challan.ConsigneeAddress };
        if (challan.CustomerId is { } customerId
            && await _db.Customers.AsNoTracking().FirstOrDefaultAsync(c => c.Id == customerId, cancellationToken) is { } customer)
        {
            consignee = consignee with { Gstin = customer.Gstin, Mobile = customer.Mobile, StateCode = customer.StateCode, StateName = GstStates.All.FirstOrDefault(s => s.Code == customer.StateCode)?.Name };
        }

        var model = new ChallanDocumentModel(challan, seller, consignee)
        {
            FssaiLicence = settings.FssaiLicenceNumber,
            Logo = company.LogoFileId is { } logoId ? await LogoAsync(logoId, cancellationToken) : null,
        };
        return new SalesDocumentFile(_renderer.RenderChallan(model, format ?? settings.InvoiceTemplate), challan.Number.Replace('/', '-') + ".pdf");
    }

    private async Task<byte[]?> LogoAsync(Guid fileId, CancellationToken cancellationToken)
    {
        try
        {
            var file = await _files.OpenAsync(fileId, null, cancellationToken);
            await using var content = file.Content;
            using var buffer = new MemoryStream();
            await content.CopyToAsync(buffer, cancellationToken);
            return buffer.ToArray();
        }
        catch (NotFoundException)
        {
            // An invoice still prints when the picture is gone.
            return null;
        }
    }

    /// <summary>The full account number is decrypted only to print it, and every use is recorded (SEC-BE-017).</summary>
    private async Task<PrintBank?> BankAsync(Guid companyId, CompanySettings settings, CancellationToken cancellationToken)
    {
        if (!settings.PrintBankOnInvoice || settings.BankName is not { } bankName || !_secrets.IsConfigured)
        {
            return null;
        }

        string? number;
        try
        {
            number = await _secrets.ReadAsync(SecretScopes.Company(companyId), CompanySettingsService.BankAccountNumberName, cancellationToken);
        }
        catch (CryptographicException)
        {
            // The secret store has logged it.
            return null;
        }

        if (number is null)
        {
            return null;
        }

        await _events.WriteAsync(
            new SecurityEvent(SecurityEvents.SecretUsed, _request.UserId, companyId)
            {
                Target = CompanySettingsService.BankAccountNumberName,
                Reason = SecretPurpose,
            },
            cancellationToken);
        return new PrintBank(bankName, settings.BankBranch, settings.BankIfsc, settings.BankAccountHolder, number);
    }

    private byte[]? UpiQr(string? upiId, string companyName, SalesInvoiceDto invoice)
    {
        // The amount due is what is still outstanding after the receipts (a paid cash bill has no QR).
        var due = invoice.Outstanding ?? invoice.GrandTotal;
        if (upiId is null || invoice.Status == SalesInvoiceStatus.Cancelled || due <= 0)
        {
            return null;
        }

        var uri = string.Create(
            CultureInfo.InvariantCulture,
            $"upi://pay?pa={Uri.EscapeDataString(upiId)}&pn={Uri.EscapeDataString(companyName)}&am={due:0.00}&cu=INR&tn={Uri.EscapeDataString(invoice.Number)}");
        return _barcodes.Png(Symbology.Qr, uri, QrScale);
    }
}
