namespace Kalgee.Domain.Sales;

/// <summary>
/// The place of supply of a sale (OQ-74): the state chosen on the invoice, else the ship-to state, else the state of the buyer's
/// GSTIN, else the buyer's billing state, else the company's own state (counter sale).
/// </summary>
public static class SalesPlaceOfSupply
{
    public static (string StateCode, PlaceOfSupplySource Source) Choose(
        string? chosenStateCode, string? shipToStateCode, string? gstinStateCode, string? billingStateCode, string companyStateCode)
    {
        if (chosenStateCode is not null)
        {
            return (chosenStateCode, PlaceOfSupplySource.Chosen);
        }

        if (shipToStateCode is not null)
        {
            return (shipToStateCode, PlaceOfSupplySource.ShipTo);
        }

        if (gstinStateCode is not null)
        {
            return (gstinStateCode, PlaceOfSupplySource.Gstin);
        }

        return billingStateCode is not null
            ? (billingStateCode, PlaceOfSupplySource.Billing)
            : (companyStateCode, PlaceOfSupplySource.Company);
    }
}
