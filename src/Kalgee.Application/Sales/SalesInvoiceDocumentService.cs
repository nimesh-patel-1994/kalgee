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
using Kalgee.Domain.Sales;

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
}

public sealed record SalesDocumentFile(byte[] Content, string FileName);
#pragma warning restore CA1819

/// <summary>Draws the GST invoice as an A4 page or an 80 mm roll (TS-031 step 5).</summary>
public interface ISalesDocumentRenderer
{
    byte[] Render(SalesDocumentModel model, InvoiceTemplate format);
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

    public SalesInvoiceDocumentService(
        IAppDbContext db,
        RequestContext request,
        SalesInvoiceQueryService invoices,
        FileService files,
        ISecretStore secrets,
        IAuditWriter events,
        IBarcodeRenderer barcodes,
        ISalesDocumentRenderer renderer)
    {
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
        // shortcut(BE-086): the amount due is the grand total while there are no receipts; upgrade with WB-2.2.3 to the outstanding amount.
        var due = invoice.GrandTotal;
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
