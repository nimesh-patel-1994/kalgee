using Kalgee.Domain.Common;
using Kalgee.Domain.Tax;

namespace Kalgee.Domain.Sales;

/// <summary>
/// A return of goods by the customer against one sales invoice (REQ-045, TS-033 step 1). Saved once, with the tax at the rates of the
/// invoice lines; the type of the invoice (B2B or B2C), its supply type and its place of supply are copied, and the note lowers what
/// the customer owes by its grand total.
/// </summary>
public sealed class CreditNote : AuditedEntity, ITenantOwned
{
    public const int MaxReasonLength = 500;

    public const int MinReasonLength = 3;

    public const int MaxLines = 100;

    /// <summary>The series code of credit note numbers (<c>CN/2627/00001</c>).</summary>
    public const string SeriesCode = "CN";

    public CreditNote()
    {
    }

    /// <summary>The id is made before the stock posting, which refers to it.</summary>
    public CreditNote(Guid id) => Id = id;

    public Guid CompanyId { get; set; }

    public required string Number { get; init; }

    public Guid SalesInvoiceId { get; init; }

    public Guid? CustomerId { get; init; }

    public DateOnly NoteDate { get; init; }

    public required string Reason { get; init; }

    public InvoiceType InvoiceType { get; init; }

    public SupplyType SupplyType { get; init; }

    public required string PlaceOfSupplyStateCode { get; init; }

    public decimal TaxableTotal { get; init; }

    public decimal CgstTotal { get; init; }

    public decimal SgstTotal { get; init; }

    public decimal IgstTotal { get; init; }

    public decimal RoundOff { get; init; }

    public decimal GrandTotal { get; init; }
}
