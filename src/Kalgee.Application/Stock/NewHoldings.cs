using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Application.Products;
using Kalgee.Domain.Stock;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Stock;

/// <summary>
/// The rules of a new batch or lot that need the database (TS-017 MS-1.4 steps 2 and 3): the unit's decimals, a batch's expiry and
/// prices (MRP and selling price default to the product's; selling above MRP is 422 <c>price-above-mrp</c>), a lot's own active supplier.
/// </summary>
internal static class NewHoldings
{
    public static async Task<NewHolding> ResolveAsync(IAppDbContext db, StockItem item, StockItemInfo info, HoldingInput input, string field, CancellationToken cancellationToken)
    {
        EnsureQuantity(input.Quantity, info, $"{field}.quantity");
        if (item.HoldingKind == HoldingKind.Lot)
        {
            if (input.SupplierId is { } supplierId && !await db.Suppliers.AnyAsync(s => s.Id == supplierId && s.Active, cancellationToken))
            {
                throw new NotFoundException();
            }

            return new NewHolding(input.Number, input.Quantity, input.UnitCost, null, input.ExpiryDate, 0, 0, input.SupplierId);
        }

        if (input.ExpiryDate is null)
        {
            throw new ValidationFailedException($"{field}.expiryDate", "A batch needs an expiry date.");
        }

        var product = await db.Products.AsNoTracking().Where(p => p.Id == item.RefId).Select(p => new { p.SellingPrice, p.Mrp }).FirstAsync(cancellationToken);
        var mrp = input.Mrp ?? product.Mrp;
        var selling = input.SellingPrice ?? product.SellingPrice;
        if (selling > mrp)
        {
            throw new BusinessRuleException(ProductProblemCodes.PriceAboveMrp, "The selling price of a batch cannot be above its MRP.");
        }

        return new NewHolding(input.Number, input.Quantity, input.UnitCost, input.ManufacturedOn, input.ExpiryDate, selling, mrp, null);
    }

    /// <summary>A quantity with more decimals than the item's unit allows is a 400 on the field (OQ-53).</summary>
    public static void EnsureQuantity(decimal quantity, StockItemInfo info, string field)
    {
        if (!StockRules.IsValidQuantity(quantity, info.UnitDecimals))
        {
            throw new ValidationFailedException(field, $"Enter a quantity more than 0 with at most {info.UnitDecimals} decimals ({info.UnitCode}).");
        }
    }
}
