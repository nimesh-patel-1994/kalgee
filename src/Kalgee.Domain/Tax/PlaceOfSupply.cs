namespace Kalgee.Domain.Tax;

/// <summary>Where a supply is taxed (TS-014 step 8): the place of supply is the buyer's state.</summary>
public static class PlaceOfSupply
{
    /// <summary>The same state code is within the state (CGST and SGST); any other is between states (IGST).</summary>
    public static SupplyType Decide(string sellerStateCode, string buyerStateCode) =>
        string.Equals(sellerStateCode, buyerStateCode, StringComparison.Ordinal) ? SupplyType.IntraState : SupplyType.InterState;
}
