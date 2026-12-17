using Kalgee.Domain.Sales;
using Kalgee.Domain.Stock;
using Kalgee.Domain.Tax;

namespace Kalgee.UnitTests.Sales;

/// <summary>The money and the rules of a sales invoice (TS-030 shared rules). Pure, no database.</summary>
[Trait("Scenario", "BE-T-195")]
[Trait("Batch", "WB-2.2.1")]
public sealed class SalesRulesTests
{
    private static SalesSums One(SalesLineInput line, bool inclusive = false, SupplyType supply = SupplyType.IntraState) =>
        SalesTotals.Calculate([line], [], inclusive, supply);

    [Fact]
    public void ExclusiveIntraState_SplitsTheTaxInHalves()
    {
        var sums = One(new SalesLineInput(3, 33.33m, 0, 18, TaxType.Taxable));

        var line = Assert.Single(sums.Lines);
        Assert.Equal(99.99m, line.Amounts.TaxableValue);
        Assert.Equal((9m, 9m, 0m), (line.CgstRate, line.SgstRate, line.IgstRate));
        Assert.Equal((9m, 9m), (sums.Cgst, sums.Sgst));
        Assert.Equal((0.01m, 118m), (sums.RoundOff, sums.GrandTotal));
    }

    [Fact]
    public void InclusivePrice_GivesTaxableAndTaxBack()
    {
        var sums = One(new SalesLineInput(1, 112, 0, 12, TaxType.Taxable), inclusive: true);

        Assert.Equal((100m, 6m, 6m, 112m), (sums.TaxableTotal, sums.Cgst, sums.Sgst, sums.GrandTotal));
    }

    [Fact]
    public void Discount_IsTakenOffBeforeTax_AndInterStateIsIgst()
    {
        var sums = One(new SalesLineInput(2, 60, 10.50m, 10, TaxType.Taxable), supply: SupplyType.InterState);

        Assert.Equal((109.50m, 10.95m, 0m), (sums.TaxableTotal, sums.Igst, sums.Cgst));
    }

    [Theory]
    [InlineData(TaxType.NilRated)]
    [InlineData(TaxType.Exempt)]
    [InlineData(TaxType.ZeroRated)]
    public void UntaxedTypes_CarryNoTaxAndNoRate(TaxType taxType)
    {
        var sums = One(new SalesLineInput(1, 100, 0, 18, taxType));

        Assert.Equal((100m, 0m, 100m), (sums.TaxableTotal, sums.Cgst + sums.Sgst + sums.Igst, sums.GrandTotal));
        Assert.Equal(0, sums.Lines[0].CgstRate + sums.Lines[0].SgstRate + sums.Lines[0].IgstRate);
    }

    [Fact]
    public void Charges_AreTaxedExclusive_AndKeptBesideTheLines()
    {
        var sums = SalesTotals.Calculate(
            [new SalesLineInput(1, 118, 0, 18, TaxType.Taxable)], [new SalesChargeInput(50, 18)], pricesIncludeTax: true, SupplyType.IntraState);

        Assert.Equal((100m, 50m, 13.50m, 13.50m, 177m), (sums.TaxableTotal, sums.ChargesTotal, sums.Cgst, sums.Sgst, sums.GrandTotal));
    }

    [Theory]
    [InlineData("1234.49", "-0.49", "1234")]
    [InlineData("1234.50", "0.50", "1235")]
    public void TheTotal_IsRoundedToTheRupee(string amount, string roundOff, string total)
    {
        var sums = One(new SalesLineInput(1, decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture), 0, 0, TaxType.Taxable));

        Assert.Equal(decimal.Parse(roundOff, System.Globalization.CultureInfo.InvariantCulture), sums.RoundOff);
        Assert.Equal(decimal.Parse(total, System.Globalization.CultureInfo.InvariantCulture), sums.GrandTotal);
    }

    [Fact]
    public void SplitDiscount_AddsUpAndStaysWithinEachPart()
    {
        Assert.Equal([6.67m, 3.33m], SalesTotals.SplitDiscount(10, [200, 100]));
        Assert.Equal([0.01m, 0.01m, 0.01m], SalesTotals.SplitDiscount(0.03m, [0.01m, 0.01m, 0.01m]));
        Assert.Equal([0m, 0m], SalesTotals.SplitDiscount(0, [0, 0]));
    }

    [Fact]
    public void Mrp_ComparesThePriceWithTax()
    {
        Assert.True(MrpRule.IsAllowed(100, 18, TaxType.Taxable, pricesIncludeTax: false, mrp: 118));
        Assert.False(MrpRule.IsAllowed(100, 18, TaxType.Taxable, pricesIncludeTax: false, mrp: 117.99m));
        Assert.True(MrpRule.IsAllowed(118, 18, TaxType.Taxable, pricesIncludeTax: true, mrp: 118));
        Assert.True(MrpRule.IsAllowed(100, 18, TaxType.Exempt, pricesIncludeTax: false, mrp: 100));
    }

    [Theory]
    [InlineData("29", "27", "33", "07", "29", PlaceOfSupplySource.Chosen)]
    [InlineData(null, "27", "33", "07", "27", PlaceOfSupplySource.ShipTo)]
    [InlineData(null, null, "33", "07", "33", PlaceOfSupplySource.Gstin)]
    [InlineData(null, null, null, "07", "07", PlaceOfSupplySource.Billing)]
    [InlineData(null, null, null, null, "24", PlaceOfSupplySource.Company)]
    public void PlaceOfSupply_TakesTheFirstSourceThatIsThere(
        string? chosen, string? shipTo, string? gstin, string? billing, string expected, PlaceOfSupplySource source)
    {
        Assert.Equal((expected, source), SalesPlaceOfSupply.Choose(chosen, shipTo, gstin, billing, "24"));
    }

    [Fact]
    public void InvoiceType_IsSuggestedFromTheGstin_AndB2bNeedsOne()
    {
        Assert.Equal(InvoiceType.B2b, InvoiceTypeRule.Suggest("24AAAAA0000A1Z5"));
        Assert.Equal(InvoiceType.B2c, InvoiceTypeRule.Suggest(null));
        Assert.True(InvoiceTypeRule.IsAllowed(InvoiceType.B2c, "24AAAAA0000A1Z5"));
        Assert.False(InvoiceTypeRule.IsAllowed(InvoiceType.B2b, null));
    }

    [Fact]
    public void WalkInDueDateAndCancelRules()
    {
        var day = new DateOnly(2026, 11, 15);

        Assert.True(SalesInvoiceRules.AllowsWalkIn(BillType.Cash));
        Assert.True(SalesInvoiceRules.AllowsWalkIn(BillType.ExhibitionSale));
        Assert.False(SalesInvoiceRules.AllowsWalkIn(BillType.Credit));
        Assert.False(SalesInvoiceRules.AllowsWalkIn(BillType.Wholesale));
        Assert.Equal(day, SalesInvoiceRules.DueDate(day, BillType.Cash, 30));
        Assert.Equal(day.AddDays(30), SalesInvoiceRules.DueDate(day, BillType.Credit, 30));
        Assert.Equal(day, SalesInvoiceRules.DueDate(day, BillType.Retail, null));
        Assert.Null(SalesInvoiceRules.CancelRefusal(SalesInvoiceStatus.Issued, day, day));
        Assert.NotNull(SalesInvoiceRules.CancelRefusal(SalesInvoiceStatus.Issued, day, day.AddDays(1)));
        Assert.NotNull(SalesInvoiceRules.CancelRefusal(SalesInvoiceStatus.Cancelled, day, day));
    }

    [Fact]
    public void Fefo_LeavesOutWhatExpiredBeforeTheDay_AndKeepsWhatExpiresThatDay()
    {
        var today = new DateOnly(2027, 1, 1);
        var at = DateTimeOffset.UnixEpoch;
        var expired = new FefoHolding(Guid.NewGuid(), 5, today.AddDays(-1), at, true);
        var endsToday = new FefoHolding(Guid.NewGuid(), 5, today, at, true);

        var allocation = FefoAllocator.Allocate([expired, endsToday], 3, sellableOn: today);
        var pinned = FefoAllocator.Allocate([expired, endsToday], 1, expired.Id, today);
        var unfiltered = FefoAllocator.Allocate([expired, endsToday], 3);

        Assert.Equal(endsToday.Id, Assert.Single(allocation.Lines).HoldingId);
        Assert.Equal((false, 0m), (pinned.Sufficient, pinned.Available));
        Assert.Equal(expired.Id, Assert.Single(unfiltered.Lines).HoldingId);
    }

    [Fact]
    public void Fefo_KeepsStockWithoutAnExpiryDate_WhenSelling()
    {
        var today = new DateOnly(2027, 1, 1);
        var undated = new FefoHolding(Guid.NewGuid(), 5, null, DateTimeOffset.UnixEpoch, true);

        var allocation = FefoAllocator.Allocate([undated], 3, sellableOn: today);

        Assert.Equal(undated.Id, Assert.Single(allocation.Lines).HoldingId);
    }
}
