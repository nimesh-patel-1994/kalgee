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
