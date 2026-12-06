namespace Kalgee.Domain.Tax;

/// <summary>The three GST rates of a default or of a product.</summary>
public sealed record GstRates(decimal Cgst, decimal Sgst, decimal Igst);
