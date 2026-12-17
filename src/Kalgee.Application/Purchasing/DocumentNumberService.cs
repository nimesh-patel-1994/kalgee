using System.Data.Common;

using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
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
    public const string GoodsReceipt = "GRN";
    public const string PurchaseBill = "PB";
    public const string DebitNote = "DN";
    public const string SupplierPayment = "PAY";

    /// <summary>The series code of sales invoices; the printed prefix is the company setting (OQ-67).</summary>
    public const string SalesInvoice = "SI";

    public const string NumberTooLong = "invoice-number-too-long";

    private readonly IAppDbContext _db;

    public DocumentNumberService(IAppDbContext db) => _db = db;

    /// <param name="prefix">The fixed prefix of the document type, for example <c>PO</c>.</param>
    /// <param name="companyId">The company of the series.</param>
    /// <param name="date">The document date, which decides the financial year.</param>
    /// <param name="now">The time stamp of the counter row.</param>
    /// <param name="cancellationToken">The request's token.</param>
    public Task<string> NextAsync(string prefix, Guid companyId, DateOnly date, DateTimeOffset now, CancellationToken cancellationToken) =>
        NextAsync(prefix, prefix, companyId, date, now, cancellationToken);

    /// <summary>
    /// The next number of the series <paramref name="seriesCode"/> printed with <paramref name="printedPrefix"/>: a change of the
    /// prefix continues the count (OQ-67). 422 <c>invoice-number-too-long</c> above 16 characters (OQ-65).
    /// </summary>
    public async Task<string> NextAsync(
        string seriesCode, string printedPrefix, Guid companyId, DateOnly date, DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(seriesCode);
        ArgumentException.ThrowIfNullOrEmpty(printedPrefix);
        var financialYear = InvoiceNumber.FinancialYear(date);
        var scope = $"{seriesCode}:{companyId:N}";
        try
        {
            var sequence = await _db.NextDocumentNumberAsync(scope, financialYear, now, cancellationToken);
            try
            {
                return InvoiceNumber.Format(printedPrefix, financialYear, sequence);
            }
            catch (InvalidOperationException)
            {
                throw new BusinessRuleException(NumberTooLong, "The next number of this year would be longer than 16 characters.");
            }
        }
        catch (DbException ex) when (PurchaseOrderLock.IsLockTimeout(ex))
        {
            // The caller's lock_timeout also covers the counter row, held until the other create commits.
            throw PurchaseOrderLock.Busy("Another document is being numbered. Try again.");
        }
    }
}
