using Kalgee.Domain.Products;

namespace Kalgee.UnitTests.Products;

/// <summary>The format rules of the product fields (TS-016 steps 1 and 3, REQ-084, OQ-31, OQ-43).</summary>
[Trait("Batch", "WB-1.4.1")]
[Trait("Scenario", "BE-T-105")]
public sealed class ProductRulesTests
{
    [Theory]
    [InlineData("2106", true)]
    [InlineData("21069099", true)]
    [InlineData("123", false)]
    [InlineData("123456789", false)]
    [InlineData("21A6", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    [InlineData("1234\n", false)]
    public void AnHsnCode_HasFourToEightDigits(string? hsn, bool valid) => Assert.Equal(valid, ProductRules.IsValidHsn(hsn));

    [Theory]
    [InlineData("SKU-1", true)]
    [InlineData("a.b_c/d-9", true)]
    [InlineData("has space", false)]
    [InlineData("", false)]
    [InlineData("x?", false)]
    [InlineData("ABC\n", false)]
    public void ASku_UsesLettersDigitsAndFewMarks(string sku, bool valid) => Assert.Equal(valid, ProductRules.IsValidSku(sku));

    [Fact]
    public void ASkuOfFortyOneCharacters_IsTooLong()
    {
        Assert.True(ProductRules.IsValidSku(new string('a', 40)));
        Assert.False(ProductRules.IsValidSku(new string('a', 41)));
    }

    [Theory]
    [InlineData("8901234567890", true)]
    [InlineData("8901234567891", false)]
    [InlineData("96385074", true)]
    [InlineData("96385075", false)]
    [InlineData("036000291452", true)]
    [InlineData("036000291453", false)]
    public void AGs1Barcode_NeedsItsCheckDigit(string barcode, bool valid)
    {
        Assert.True(Barcode.IsGs1Length(barcode));
        Assert.Equal(valid, Barcode.HasValidCheckDigit(barcode));
    }

    [Theory]
    [InlineData("ABC-123", false)]
    [InlineData("12345", false)]
    [InlineData("890123456789012", false)]
    public void ABarcodeOfAnotherKind_HasNoCheckDigitRule(string barcode, bool gs1) => Assert.Equal(gs1, Barcode.IsGs1Length(barcode));

    [Theory]
    [InlineData("ABC-123", true)]
    [InlineData("with space", false)]
    [InlineData("tab\there", false)]
    [InlineData("accent\u00e9", false)]
    [InlineData("", false)]
    public void ABarcode_IsPrintableAscii(string barcode, bool valid) => Assert.Equal(valid, Barcode.IsPrintableAscii(barcode));
}
