using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Application.Tax;
using Kalgee.Domain.Products;
using Kalgee.Domain.Tax;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Products;

/// <summary>The tax rates a product takes (TS-016 step 3), the record of their changes, and "apply the default to selected" (step 5).</summary>
public sealed class ProductTaxService
{
    private readonly IAppDbContext _db;
    private readonly IClock _clock;
    private readonly RequestContext _request;

    public ProductTaxService(IAppDbContext db, IClock clock, RequestContext request)
    {
        _db = db;
        _clock = clock;
        _request = request;
    }

    /// <summary>
    /// The rates a product is saved with: none and not on the default when it is not taxable; the company's default when it is on
    /// it; otherwise its own, which must follow the rules of the company default (CGST = SGST, IGST their sum and a rate of the master).
    /// </summary>
    public async Task<(bool OnDefault, GstRates Rates)> ResolveAsync(TaxType type, bool onDefault, GstRatesDto? own, CancellationToken cancellationToken)
    {
        if (type != TaxType.Taxable)
        {
            return (false, new GstRates(0, 0, 0));
        }

        var defaults = await _db.CompanyTaxDefaults.AsNoTracking().FirstOrDefaultAsync(cancellationToken);
        if (onDefault)
        {
            return defaults is null
                ? throw new BusinessRuleException(ProductProblemCodes.TaxDefaultsNotSet, "Set the company's default tax first, or enter the rates of the product.")
                : (true, new GstRates(defaults.CgstRate, defaults.SgstRate, defaults.IgstRate));
        }

        var rates = own ?? throw new ValidationFailedException("rates", "Enter the rates, or use the company default.");
        if (!CompanyTaxDefaults.IsValidSplit(rates.CgstRate, rates.SgstRate, rates.IgstRate))
        {
            throw new BusinessRuleException(TaxProblemCodes.InvalidTaxSplit, "CGST and SGST must be equal, and IGST their sum.");
        }

        var systemId = defaults?.TaxSystemId
            ?? await _db.TaxSystems.Where(s => s.Code == TaxSystem.IndiaGst).Select(s => s.Id).SingleAsync(cancellationToken);
        return await _db.TaxRates.AnyAsync(r => r.TaxSystemId == systemId && r.Rate == rates.IgstRate, cancellationToken)
            ? (false, new GstRates(rates.CgstRate, rates.SgstRate, rates.IgstRate))
            : throw new BusinessRuleException(TaxProblemCodes.RateNotInTaxMaster, "The IGST rate is not a rate of the tax system.");
    }

    /// <summary>Adds the record of a change of one product's rates; the caller saves it with the change.</summary>
    public void AddChange(Product product, GstRates? oldRates, TaxRateChangeSource source)
    {
        ArgumentNullException.ThrowIfNull(product);
        _db.TaxRateChanges.Add(new TaxRateChange
        {
            Scope = TaxRateChangeScope.Product,
            ProductId = product.Id,
            Source = source,
            OldCgst = oldRates?.Cgst,
            OldSgst = oldRates?.Sgst,
            OldIgst = oldRates?.Igst,
            NewCgst = product.CgstRate,
            NewSgst = product.SgstRate,
            NewIgst = product.IgstRate,
            ProductsAffected = 1,
            ChangedBy = _request.UserId,
            ViaImpersonation = _request.ViaImpersonation,
            ChangedAt = _clock.UtcNow,
        });
    }

    /// <summary>
    /// Puts the selected taxable products back on the current default, in one transaction. One id that is not the company's refuses
    /// the whole request. Products that do not carry tax are skipped, and so are those already on the default.
    /// </summary>
    public async Task<ApplyTaxDefaultResultDto> ApplyDefaultAsync(IReadOnlyList<Guid> productIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(productIds);
        var ids = productIds.Distinct().ToList();
        var products = await _db.Products.Where(p => ids.Contains(p.Id)).ToListAsync(cancellationToken);
        if (products.Count != ids.Count)
        {
            throw new NotFoundException();
        }

        var defaults = await _db.CompanyTaxDefaults.AsNoTracking().FirstOrDefaultAsync(cancellationToken)
            ?? throw new BusinessRuleException(ProductProblemCodes.TaxDefaultsNotSet, "Set the company's default tax first.");
        var rates = new GstRates(defaults.CgstRate, defaults.SgstRate, defaults.IgstRate);
        var updated = 0;
        foreach (var product in products.Where(p => p.TaxType == TaxType.Taxable && !(p.TaxOnDefault && p.Rates == rates)))
        {
            var old = product.Rates;
            product.SetRates(rates);
            product.TaxOnDefault = true;
            if (old != rates)
            {
                AddChange(product, old, TaxRateChangeSource.ApplyDefault);
            }

            updated++;
        }

        await _db.SaveChangesAsync(cancellationToken);
        return new ApplyTaxDefaultResultDto(updated);
    }
}
