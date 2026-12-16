namespace Kalgee.Domain.Purchasing;

/// <summary>An amount in rupees in words, Indian grouping (thousand, lakh, crore), for the printed bill (TS-028 step 7). Pure.</summary>
public static class AmountInWords
{
    private static readonly string[] Small =
    [
        "Zero", "One", "Two", "Three", "Four", "Five", "Six", "Seven", "Eight", "Nine", "Ten", "Eleven", "Twelve", "Thirteen", "Fourteen",
        "Fifteen", "Sixteen", "Seventeen", "Eighteen", "Nineteen",
    ];

    private static readonly string[] Tens = ["", "", "Twenty", "Thirty", "Forty", "Fifty", "Sixty", "Seventy", "Eighty", "Ninety"];

    /// <summary>For example 5460.50 is "Rupees Five Thousand Four Hundred Sixty and Fifty Paise Only".</summary>
    public static string Rupees(decimal amount)
    {
        var paise = (long)Math.Round(Math.Abs(amount) * 100, 0, MidpointRounding.AwayFromZero);
        var rupees = paise / 100;
        var rest = (int)(paise % 100);
        var words = "Rupees " + Number(rupees) + (rest > 0 ? " and " + Number(rest) + " Paise" : string.Empty) + " Only";
        return amount < 0 ? "Minus " + words : words;
    }

    private static string Number(long value)
    {
        if (value < 20)
        {
            return Small[value];
        }

        if (value < 100)
        {
            return Tens[value / 10] + (value % 10 > 0 ? " " + Small[value % 10] : string.Empty);
        }

        var (unit, name) = value switch
        {
            >= 10_000_000 => (10_000_000L, "Crore"),
            >= 100_000 => (100_000L, "Lakh"),
            >= 1_000 => (1_000L, "Thousand"),
            _ => (100L, "Hundred"),
        };
        var head = Number(value / unit) + " " + name;
        return value % unit > 0 ? head + " " + Number(value % unit) : head;
    }
}
