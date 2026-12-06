namespace Kalgee.Domain.Tax;

/// <summary>The taxable value of an amount and the GST on it.</summary>
public sealed record GstSplit(decimal TaxableValue, decimal Cgst, decimal Sgst, decimal Igst)
{
    public decimal Tax => Cgst + Sgst + Igst;

    public decimal Total => TaxableValue + Tax;
}
