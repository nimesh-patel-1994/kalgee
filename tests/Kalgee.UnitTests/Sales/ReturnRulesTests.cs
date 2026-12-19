using Kalgee.Domain.Sales;

namespace Kalgee.UnitTests.Sales;

/// <summary>The pro rata reversal of credit notes, the quantities of a delivery challan and the six-digit HSN rule (TS-033). Pure, no database.</summary>
[Trait("Batch", "WB-2.2.4")]
public sealed class ReturnRulesTests
{
    [Fact]
    [Trait("Scenario", "BE-T-218")]
    public void ThreeSingleReturns_OfALineWorth100_Reverse33_33_33_34_AndSumToTheLine()
    {
        var first = CreditNoteReversal.Taxable(100m, 3, 0, 0, 1);
        var second = CreditNoteReversal.Taxable(100m, 3, 1, first, 1);
        var third = CreditNoteReversal.Taxable(100m, 3, 2, first + second, 1);

        Assert.Equal([33.33m, 33.33m, 33.34m], [first, second, third]);
        Assert.Equal(100m, first + second + third);
    }

    [Fact]
    [Trait("Scenario", "BE-T-218")]
    public void AReturn_TakesTheStoredTaxable_SoTheDiscountOfTheInvoiceIsAlreadyIn()
    {
        // 4 x 50.00 = 200.00 less a discount of 20.00 is a stored taxable of 180.00.
        Assert.Equal(90m, CreditNoteReversal.Taxable(180m, 4, 0, 0, 2));
        Assert.Equal(45m, CreditNoteReversal.Taxable(180m, 4, 0, 0, 1));
    }

    [Fact]
    [Trait("Scenario", "BE-T-218")]
    public void TheReturnThatTakesTheLastQuantity_TakesTheRemainderWhateverTheRounding()
    {
        // 2 of 3 first: 66.67; the last one takes 33.33, not 33.33 from a fresh division of 100.00.
        var first = CreditNoteReversal.Taxable(100m, 3, 0, 0, 2);
        Assert.Equal(66.67m, first);
        Assert.Equal(33.33m, CreditNoteReversal.Taxable(100m, 3, 2, first, 1));
        // Seven units at 10.00 each: the last of 7 single returns closes the line exactly.
        decimal reversed = 0;
        for (var returned = 0; returned < 7; returned++)
        {
            reversed += CreditNoteReversal.Taxable(70.01m, 7, returned, reversed, 1);
        }

        Assert.Equal(70.01m, reversed);
    }

    [Fact]
    [Trait("Scenario", "BE-T-218")]
    public void TheReturnThatTakesTheLastQuantity_TakesTheStoredTaxLessWhatWasReversed_PerComponent()
    {
        // The computed amount of the last return would be 0.21; the stored tax of the line less the two earlier returns is 0.20.
        Assert.Equal(0.20m, CreditNoteReversal.Tax(0.21m, 0.60m, 0.40m, takesLastQuantity: true));
        Assert.Equal(0.21m, CreditNoteReversal.Tax(0.21m, 0.60m, 0.20m, takesLastQuantity: false));
        Assert.Equal(0m, CreditNoteReversal.Tax(0m, 0m, 0m, takesLastQuantity: true));
    }

    [Fact]
    [Trait("Scenario", "BE-T-218")]
    public void WhatCanBeReturned_IsWhatWasSoldLessWhatCameBackAlready()
    {
        Assert.Equal(3m, CreditNoteReversal.Returnable(10, 7));
        Assert.Equal(0m, CreditNoteReversal.Returnable(10, 10));
    }

    [Fact]
    [Trait("Scenario", "BE-T-218")]
    public void AChallanOf10_Invoiced6_HasOpen4_AndRefusesAReturnOf5()
    {
        Assert.Equal(4m, ChallanRules.OpenQty(10, 6, 0));
        Assert.Equal(1m, ChallanRules.OpenQty(10, 6, 3));
        Assert.Null(ChallanRules.Refusal(4, 4));
        Assert.Contains("4", ChallanRules.Refusal(5, 4), StringComparison.Ordinal);
        Assert.NotNull(ChallanRules.Refusal(0.001m, 0));
    }

    [Fact]
    [Trait("Scenario", "BE-T-218")]
    public void AChallan_IsClosedOnlyWhenNothingIsOpenOnAnyLine()
    {
        Assert.Equal(ChallanStatus.Open, ChallanRules.StatusOf([(10m, 6m, 0m), (5m, 5m, 0m)]));
        Assert.Equal(ChallanStatus.Closed, ChallanRules.StatusOf([(10m, 6m, 4m), (5m, 5m, 0m)]));
        Assert.Equal(ChallanStatus.Open, ChallanRules.StatusOf([(10m, 0m, 0m)]));
    }

    [Theory]
    [Trait("Scenario", "BE-T-224")]
    [InlineData("2106", true, false)]
    [InlineData("2106", false, true)]
    [InlineData("210690", true, true)]
    [InlineData("21069099", true, true)]
    [InlineData("", true, false)]
    [InlineData(null, false, true)]
    public void TheSixDigitRule_RefusesAShortCodeOnlyWhenItIsRequired(string? hsn, bool required, bool allowed) =>
        Assert.Equal(allowed, HsnDigitsPolicy.IsAllowed(hsn, required));
}
