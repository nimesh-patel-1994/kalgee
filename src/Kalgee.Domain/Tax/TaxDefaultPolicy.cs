namespace Kalgee.Domain.Tax;

/// <summary>The tax of one product: its rates, and whether they are the company's default.</summary>
public sealed record ProductTax(Guid ProductId, GstRates Rates, bool OnDefault);

/// <summary>Which products a change of the company's default reaches (TS-014 step 5).</summary>
public static class TaxDefaultPolicy
{
    /// <summary>The products that change, with their new rates: those on the default. A product with its own rates is left alone.</summary>
    public static IReadOnlyList<ProductTax> Apply(IEnumerable<ProductTax> products, GstRates newDefault) =>
        [.. products.Where(p => p.OnDefault).Select(p => p with { Rates = newDefault })];
}
