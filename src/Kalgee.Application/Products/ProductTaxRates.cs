using Kalgee.Application.Common;
using Kalgee.Application.Tax;
using Kalgee.Domain.Tax;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Products;

/// <summary>
/// The products that follow the company's default tax move with it (TS-016 step 4, TS-016.Q2): one set update on the taxable
/// products on the default. A product with its own rates is left alone, which is the rule of <see cref="TaxDefaultPolicy"/>.
/// </summary>
public sealed class ProductTaxRates : IProductTaxRates
{
    private readonly IAppDbContext _db;
    private readonly IClock _clock;

    public ProductTaxRates(IAppDbContext db, IClock clock)
    {
        _db = db;
        _clock = clock;
    }

    public Task<int> FollowDefaultAsync(GstRates? oldRates, GstRates newRates, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(newRates);
        var now = _clock.UtcNow;
        // A bulk update skips the interceptors: the change of the default is recorded in tax_rate_changes with the count.
        return _db.Products
            .Where(p => p.TaxOnDefault && p.TaxType == TaxType.Taxable)
            .ExecuteUpdateAsync(
                set => set
                    .SetProperty(p => p.CgstRate, newRates.Cgst)
                    .SetProperty(p => p.SgstRate, newRates.Sgst)
                    .SetProperty(p => p.IgstRate, newRates.Igst)
                    .SetProperty(p => p.UpdatedAt, now),
                cancellationToken);
    }
}
