namespace Kalgee.Domain.CompanySetup;

/// <summary>The stock rules of every company (REQ-059): shown, never stored and never changed.</summary>
public static class StockRules
{
    public const bool Fefo = true;

    public const bool NegativeStockAllowed = false;
}
