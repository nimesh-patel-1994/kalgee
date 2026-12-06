using Kalgee.Application.Products;
using Kalgee.Application.Tax;
using Kalgee.Domain.Tax;

namespace Kalgee.UnitTests.Products;

/// <summary>The request shape of a product, before the database is asked (TS-016 steps 1 to 3, BE-050).</summary>
[Trait("Batch", "WB-1.4.1")]
[Trait("Scenario", "BE-T-105")]
public sealed class ProductWriteRequestValidatorTests
{
    private readonly ProductWriteRequestValidator _validator = new();

    private static ProductWriteRequest Valid() => new()
    {
        Name = "Sample Item",
        Sku = "SKU-1",
        CategoryId = Guid.NewGuid(),
        UnitId = Guid.NewGuid(),
        Mrp = 100,
        SellingPrice = 95,
        HsnCode = "2106",
        TaxType = TaxType.Taxable,
        TaxOnDefault = true,
    };

    private List<string> Fields(ProductWriteRequest request) => [.. _validator.Validate(request).Errors.Select(e => e.PropertyName).Distinct().Order()];

    [Fact]
    public void AValidProduct_HasNoErrors() => Assert.Empty(Fields(Valid()));

    [Fact]
    public void AThreeDigitHsn_IsRefusedOnTheHsnCode() => Assert.Equal(["HsnCode"], Fields(Valid() with { HsnCode = "123" }));

    [Fact]
    public void WithBothOrNeitherCategory_TheCategoryIsRefused()
    {
        Assert.Equal(["CategoryId"], Fields(Valid() with { GlobalCategoryId = Guid.NewGuid() }));
        Assert.Equal(["CategoryId"], Fields(Valid() with { CategoryId = null }));
        Assert.Empty(Fields(Valid() with { CategoryId = null, GlobalCategoryId = Guid.NewGuid() }));
    }

    [Theory]
    [InlineData("8901234567891", true)]
    [InlineData("8901234567890", false)]
    [InlineData("has space", true)]
    public void ABarcode_IsPrintableWithAGoodCheckDigit(string barcode, bool refused) =>
        Assert.Equal(refused ? ["Barcode"] : [], Fields(Valid() with { Barcode = barcode }));

    [Fact]
    public void Prices_AreMoney()
    {
        Assert.Equal(["Mrp"], Fields(Valid() with { Mrp = -1 }));
        Assert.Equal(["SellingPrice"], Fields(Valid() with { SellingPrice = 10.123m }));
        Assert.Equal(["CostPrice"], Fields(Valid() with { CostPrice = 100_000_000m }));
        Assert.Equal(["WholesalePrice"], Fields(Valid() with { WholesalePrice = -0.01m }));
    }

    [Fact]
    public void OwnRates_AreNeededWhenTaxableAndNotOnTheDefault_AndRangeChecked()
    {
        Assert.Equal(["Rates"], Fields(Valid() with { TaxOnDefault = false }));
        Assert.Empty(Fields(Valid() with { TaxType = TaxType.Exempt, TaxOnDefault = false }));
        Assert.Equal(["Rates.CgstRate", "Rates.SgstRate"], Fields(Valid() with { TaxOnDefault = false, Rates = new GstRatesDto(60, 60, 100) }));
        Assert.Equal(["Rates.IgstRate"], Fields(Valid() with { TaxOnDefault = false, Rates = new GstRatesDto(6, 6, 12.123m) }));
    }

    [Fact]
    public void NameSkuAndDescription_KeepTheirLimits()
    {
        Assert.Equal(["Name"], Fields(Valid() with { Name = new string('x', 201) }));
        Assert.Equal(["Sku"], Fields(Valid() with { Sku = "no spaces" }));
        Assert.Equal(["Description"], Fields(Valid() with { Description = new string('x', 4001) }));
    }
}
