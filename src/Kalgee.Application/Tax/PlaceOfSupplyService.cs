using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Domain.Tax;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Tax;

/// <summary>Whether a supply carries CGST and SGST or IGST, and the amounts when a price and a rate are sent (TS-014 step 8).</summary>
public sealed class PlaceOfSupplyService
{
    private readonly IAppDbContext _db;
    private readonly ITenantContext _tenant;

    public PlaceOfSupplyService(IAppDbContext db, ITenantContext tenant)
    {
        _db = db;
        _tenant = tenant;
    }

    /// <param name="request">Already validated: it names a buyer, and every state code and GSTIN in it is real.</param>
    public async Task<PlaceOfSupplyResultDto> CalculateAsync(PlaceOfSupplyRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var buyer = Gstin.Parse(request.BuyerGstin, out _)?.StateCode ?? request.BuyerStateCode.TrimToNull()!;
        var seller = request.SellerStateCode.TrimToNull() ?? await OwnStateAsync(cancellationToken);
        var supply = PlaceOfSupply.Decide(seller, buyer);

        GstSplit? split = null;
        if (request is { Amount: { } amount, RatePercent: { } sent })
        {
            var inclusive = request.PricesIncludeTax ?? await CompanyPricesIncludeTaxAsync(cancellationToken);
            split = TaxCalculator.Calculate(amount, sent, inclusive, request.TaxType, supply);
        }

        // Without a rate there is nothing to list; anything but a taxable supply carries no tax.
        IReadOnlyList<PlaceOfSupplyComponentDto> components = [];
        if (request.RatePercent is { } rate)
        {
            var charged = request.TaxType == TaxType.Taxable ? rate : 0;
            components = supply == SupplyType.IntraState
                ?
                [
                    new(GstComponentCode.Cgst, charged / 2) { Amount = split?.Cgst },
                    new(GstComponentCode.Sgst, charged / 2) { Amount = split?.Sgst },
                ]
                : [new(GstComponentCode.Igst, charged) { Amount = split?.Igst }];
        }

        return new PlaceOfSupplyResultDto(seller, buyer, buyer, supply, components)
        {
            TaxableValue = split?.TaxableValue,
            TotalTax = split?.Tax,
            Total = split?.Total,
        };
    }

    private async Task<string> OwnStateAsync(CancellationToken cancellationToken)
    {
        var companyId = _tenant.CompanyId
            ?? throw new ValidationFailedException("sellerStateCode", "sellerStateCode is required without a company.");
        return await _db.Companies.AsNoTracking().Where(c => c.Id == companyId).Select(c => c.StateCode).SingleAsync(cancellationToken);
    }

    /// <summary>The company setting; prices exclude tax before the first save and for a caller without a company.</summary>
    private async Task<bool> CompanyPricesIncludeTaxAsync(CancellationToken cancellationToken) =>
        _tenant.CompanyId is not null
        && await _db.CompanyTaxDefaults.AsNoTracking().AnyAsync(d => d.PricesIncludeTax, cancellationToken);
}
