using System.Buffers.Text;

using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Domain.Companies;
using Kalgee.Domain.CompanySetup;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Sales;

/// <summary>What a valid token opens.</summary>
public sealed record SharedInvoice(Guid CompanyId, Guid SalesInvoiceId);

/// <summary>Finds the invoice of a share token across companies: the one read made before a tenant is known (SEC-BE-028).</summary>
[AllowCrossTenantQuery("share token lookup by hash")]
public sealed class SharedInvoiceLookup
{
    private readonly IAppDbContext _db;
    private readonly IClock _clock;

    public SharedInvoiceLookup(IAppDbContext db, IClock clock)
    {
        _db = db;
        _clock = clock;
    }

    /// <summary>Null for an unknown, expired or revoked token and for a suspended or removed company. Index: <c>ux_invoice_share_links_token</c>.</summary>
    public async Task<SharedInvoice?> FindAsync(byte[] tokenHash, CancellationToken cancellationToken)
    {
        var now = _clock.UtcNow;
        return await _db.InvoiceShareLinks.IgnoreQueryFilters().AsNoTracking()
            .Where(l => l.TokenHash == tokenHash && l.RevokedAt == null && l.ExpiresAt > now
                && _db.Companies.Any(c => c.Id == l.CompanyId && c.Status != CompanyStatus.Suspended && c.DeletedAt == null && c.PurgedAt == null))
            .Select(l => new SharedInvoice(l.CompanyId, l.SalesInvoiceId))
            .FirstOrDefaultAsync(cancellationToken);
    }
}

/// <summary>The anonymous invoice PDF behind a share link (TS-031 step 8).</summary>
public sealed class SharedInvoiceService
{
    public const string InvalidCode = "share-link-invalid";

    private const int TokenLength = 43;

    private readonly IAppDbContext _db;
    private readonly RequestContext _request;
    private readonly IClock _clock;
    private readonly SharedInvoiceLookup _lookup;
    private readonly SalesInvoiceDocumentService _documents;

    public SharedInvoiceService(
        IAppDbContext db, RequestContext request, IClock clock, SharedInvoiceLookup lookup, SalesInvoiceDocumentService documents)
    {
        _db = db;
        _request = request;
        _clock = clock;
        _lookup = lookup;
        _documents = documents;
    }

    /// <param name="token">The token of the link; it gives this one PDF and nothing else.</param>
    /// <param name="format"><c>a4</c> or <c>thermal</c>; anything else is the company's template.</param>
    /// <param name="cancellationToken">Cancellation.</param>
    public async Task<SalesDocumentFile> OpenAsync(string token, string? format, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(token);
        var hash = InvoiceShareService.HashOf(token);
        var shared = (token.Length == TokenLength && Base64Url.IsValid(token) ? await _lookup.FindAsync(hash, cancellationToken) : null)
            ?? throw new NotFoundException(InvalidCode, "This link is no longer valid.");

        // From here the request reads inside the company of the link only.
        _request.CompanyId = shared.CompanyId;
        InvoiceTemplate? template = format switch
        {
            "a4" => InvoiceTemplate.Standard,
            "thermal" => InvoiceTemplate.Thermal,
            _ => null,
        };
        var file = await _documents.GetPdfAsync(shared.SalesInvoiceId, template, cancellationToken);
        var now = _clock.UtcNow;
        await _db.InvoiceShareLinks.Where(l => l.TokenHash == hash)
            .ExecuteUpdateAsync(s => s.SetProperty(l => l.OpenCount, l => l.OpenCount + 1).SetProperty(l => l.LastOpenedAt, now), cancellationToken);
        return file;
    }
}
