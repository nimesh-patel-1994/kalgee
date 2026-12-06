using Kalgee.Domain.Tax;

namespace Kalgee.Application.Tax;

/// <summary>The tax rates stored on products, as far as a change of the default needs them (TS-014 step 5).</summary>
public interface IProductTaxRates
{
    /// <summary>
    /// Moves the products on the default to <paramref name="newRates"/> inside the caller's transaction and returns how many
    /// moved (the rule of <see cref="TaxDefaultPolicy"/>, set based).
    /// </summary>
    Task<int> FollowDefaultAsync(GstRates? oldRates, GstRates newRates, CancellationToken cancellationToken);
}

/// <summary>There are no products yet.</summary>
// shortcut(BE-066): no product follows the default, so the count is 0; upgrade in WB-1.4.1 with the products table (OQ-21).
public sealed class NoProductTaxRates : IProductTaxRates
{
    public Task<int> FollowDefaultAsync(GstRates? oldRates, GstRates newRates, CancellationToken cancellationToken) => Task.FromResult(0);
}
