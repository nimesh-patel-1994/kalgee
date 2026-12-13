using Kalgee.Application.Common;
using Kalgee.Domain.Billing;

namespace Kalgee.Application.Purchasing;

/// <summary>
/// Numbers of the purchasing documents (TS-025 shared rules, OQ-56): one series per company, document type and financial year in the
/// platform's <c>document_sequences</c>, the company id being part of the scope. The upsert locks the row until the caller's
/// transaction ends, so a rollback releases the number.
/// </summary>
public sealed class DocumentNumberService
{
    public const string PurchaseOrder = "PO";

    private readonly IAppDbContext _db;

    public DocumentNumberService(IAppDbContext db) => _db = db;

    /// <param name="prefix">The fixed prefix of the document type, for example <c>PO</c>.</param>
    /// <param name="companyId">The company of the series.</param>
    /// <param name="date">The document date, which decides the financial year.</param>
    /// <param name="now">The time stamp of the counter row.</param>
    /// <param name="cancellationToken">The request's token.</param>
    public async Task<string> NextAsync(string prefix, Guid companyId, DateOnly date, DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(prefix);
        var financialYear = InvoiceNumber.FinancialYear(date);
        var scope = $"{prefix}:{companyId:N}";
        return InvoiceNumber.Format(prefix, financialYear, await _db.NextDocumentNumberAsync(scope, financialYear, now, cancellationToken));
    }
}
