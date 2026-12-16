using System.Text.Json.Serialization;

namespace Kalgee.Application.Purchasing;

/// <summary>Contract <c>SupplierLedger.items.documentType</c>.</summary>
public enum LedgerDocumentType
{
    [JsonStringEnumMemberName("bill")]
    Bill,

    [JsonStringEnumMemberName("payment")]
    Payment,

    [JsonStringEnumMemberName("debit-note")]
    DebitNote,
}

public sealed record SupplierLedgerQuery(int? Page, int? PageSize, DateOnly? FromDate, DateOnly? ToDate);

public sealed record AgeingQuery(int? Page, int? PageSize, DateOnly? AsOf);

public sealed record LedgerEntryDto(DateOnly Date, LedgerDocumentType DocumentType, Guid DocumentId, string Number, decimal Debit, decimal Credit, decimal Balance)
{
    /// <summary>The supplier's bill number or the payment's reference.</summary>
    public string? Reference { get; init; }
}

/// <summary>Contract schema <c>SupplierLedger</c>: positive balances are payable to the supplier.</summary>
public sealed record SupplierLedgerDto(
    Guid SupplierId,
    string SupplierName,
    decimal OpeningBalance,
    decimal ClosingBalance,
    IReadOnlyList<LedgerEntryDto> Items,
    int Page,
    int PageSize,
    long TotalCount,
    bool HasNextPage);

/// <summary>Contract schema <c>AgeingRow</c>; the totals row has no supplier.</summary>
public sealed record AgeingRowDto(
    Guid? SupplierId,
    string? SupplierName,
    decimal NotDue,
    decimal Days1To30,
    decimal Days31To60,
    decimal Days61To90,
    decimal Over90,
    decimal UnallocatedCredit,
    decimal Net);

public sealed record PayableAgeingDto(DateOnly AsOf, AgeingRowDto Totals, IReadOnlyList<AgeingRowDto> Items, int Page, int PageSize, long TotalCount, bool HasNextPage);
