namespace Kalgee.Domain.Tax;

/// <summary>A GST state code of India (TS-005 step 8): the first two characters of a GSTIN.</summary>
public sealed record GstState(string Code, string Name, bool IsUnionTerritory);

/// <summary>The codes seeded into <c>gst_states</c> and accepted in a GSTIN: 01 to 38, 97 and 99.</summary>
public static class GstStates
{
    public static IReadOnlyList<GstState> All { get; } =
    [
        new("01", "Jammu and Kashmir", true),
        new("02", "Himachal Pradesh", false),
        new("03", "Punjab", false),
        new("04", "Chandigarh", true),
        new("05", "Uttarakhand", false),
        new("06", "Haryana", false),
        new("07", "Delhi", true),
        new("08", "Rajasthan", false),
        new("09", "Uttar Pradesh", false),
        new("10", "Bihar", false),
        new("11", "Sikkim", false),
        new("12", "Arunachal Pradesh", false),
        new("13", "Nagaland", false),
        new("14", "Manipur", false),
        new("15", "Mizoram", false),
        new("16", "Tripura", false),
        new("17", "Meghalaya", false),
        new("18", "Assam", false),
        new("19", "West Bengal", false),
        new("20", "Jharkhand", false),
        new("21", "Odisha", false),
        new("22", "Chhattisgarh", false),
        new("23", "Madhya Pradesh", false),
        new("24", "Gujarat", false),
        new("25", "Daman and Diu", true),
        new("26", "Dadra and Nagar Haveli and Daman and Diu", true),
        new("27", "Maharashtra", false),
        new("28", "Andhra Pradesh (before division)", false),
        new("29", "Karnataka", false),
        new("30", "Goa", false),
        new("31", "Lakshadweep", true),
        new("32", "Kerala", false),
        new("33", "Tamil Nadu", false),
        new("34", "Puducherry", true),
        new("35", "Andaman and Nicobar Islands", true),
        new("36", "Telangana", false),
        new("37", "Andhra Pradesh", false),
        new("38", "Ladakh", true),
        new("97", "Other Territory", true),
        new("99", "Centre Jurisdiction", false),
    ];

    private static readonly HashSet<string> Codes = [.. All.Select(s => s.Code)];

    public static bool Exists(string code) => Codes.Contains(code);
}
