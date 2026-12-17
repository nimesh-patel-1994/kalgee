namespace Kalgee.Domain.Sales;

/// <summary>B2B is suggested for a buyer with a GSTIN and refused without one; a buyer with a GSTIN may still be billed B2C (OQ-76).</summary>
public static class InvoiceTypeRule
{
    public static InvoiceType Suggest(string? buyerGstin) => buyerGstin is null ? InvoiceType.B2c : InvoiceType.B2b;

    public static bool IsAllowed(InvoiceType type, string? buyerGstin) => type != InvoiceType.B2b || buyerGstin is not null;
}
