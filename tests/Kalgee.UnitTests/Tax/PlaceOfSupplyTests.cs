using Kalgee.Application.Tax;
using Kalgee.Domain.Tax;

namespace Kalgee.UnitTests.Tax;

/// <summary>CGST and SGST or IGST, from the two states (TS-014 step 8).</summary>
[Trait("Batch", "WB-1.3.3")]
[Trait("Scenario", "BE-T-100")]
public sealed class PlaceOfSupplyTests
{
    [Theory]
    [InlineData("24", "27", SupplyType.InterState)]
    [InlineData("24", "24", SupplyType.IntraState)]
    [InlineData("24", "97", SupplyType.InterState)]
    public void Decide_ComparesTheStates(string seller, string buyer, SupplyType expected) =>
        Assert.Equal(expected, PlaceOfSupply.Decide(seller, buyer));

    [Theory]
    [InlineData(null, null, "buyerStateCode")]
    [InlineData(null, "00", "buyerStateCode")]
    [InlineData("not-a-gstin", null, "BuyerGstin")]
    public void Validator_RefusesAMissingOrUnknownBuyer(string? gstin, string? state, string field)
    {
        var result = new PlaceOfSupplyRequestValidator().Validate(new PlaceOfSupplyRequest { BuyerGstin = gstin, BuyerStateCode = state });

        Assert.Equal(field, Assert.Single(result.Errors).PropertyName, ignoreCase: true);
    }
}
