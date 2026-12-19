namespace Kalgee.Domain.Sales;

/// <summary>The quantities and the status of a delivery challan (TS-033 steps 3 and 4). Pure.</summary>
public static class ChallanRules
{
    /// <summary>Sent, less what was invoiced and what came back; never below 0.</summary>
    public static decimal OpenQty(decimal sent, decimal invoiced, decimal returned) => Math.Max(0m, sent - invoiced - returned);

    /// <summary>Null when <paramref name="requested"/> fits in what is open; otherwise the reason it is refused.</summary>
    public static string? Refusal(decimal requested, decimal open) =>
        requested <= open ? null : string.Create(System.Globalization.CultureInfo.InvariantCulture, $"More than the {open:0.###} still open on the challan.");

    /// <summary>Closed when nothing is open on any line.</summary>
    public static ChallanStatus StatusOf(IEnumerable<(decimal Sent, decimal Invoiced, decimal Returned)> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        return lines.All(l => OpenQty(l.Sent, l.Invoiced, l.Returned) == 0) ? ChallanStatus.Closed : ChallanStatus.Open;
    }
}
