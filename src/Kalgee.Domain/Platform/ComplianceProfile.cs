namespace Kalgee.Domain.Platform;

public enum ComplianceProfileCode
{
    Food,
    Packaged,
    Other,
}

/// <summary>The extra product fields a category asks for (REQ-015, REQ-083). Seeded reference data, never edited by the API.</summary>
public sealed class ComplianceProfile
{
    public required ComplianceProfileCode Code { get; init; }

    public required string Name { get; init; }

    /// <summary>JSON array of the contract's <c>ComplianceField</c>.</summary>
    public required string Fields { get; init; }
}

public static class ComplianceProfiles
{
    // The fields of TS-011 step 6; from WB-1.4.1 packaged food carries FSSAI and Legal Metrology fields and packaged goods may state
    // their dimensions (OQ-38). Changing them needs a migration.
    private const string FoodFields = """
        [{"code":"vegStatus","label":"Vegetarian or non-vegetarian","type":"choice","required":true,"choices":["Vegetarian","Non-vegetarian"]},
         {"code":"ingredients","label":"Ingredients","type":"long-text","required":true},
         {"code":"nutrition","label":"Nutrition per 100 g or 100 ml","type":"long-text","required":true},
         {"code":"allergens","label":"Allergens","type":"long-text","required":true},
         {"code":"storage","label":"Storage and usage instructions","type":"long-text","required":true},
         {"code":"manufacturer","label":"Manufacturer or packer name and address","type":"long-text","required":true},
         {"code":"genericName","label":"Generic name","type":"text","required":true},
         {"code":"netQuantity","label":"Net quantity","type":"text","required":true},
         {"code":"consumerCare","label":"Consumer care contact","type":"long-text","required":true},
         {"code":"countryOfOrigin","label":"Country of origin (imports)","type":"text","required":false}]
        """;

    private const string PackagedFields = """
        [{"code":"manufacturer","label":"Manufacturer or packer name and address","type":"long-text","required":true},
         {"code":"genericName","label":"Generic name","type":"text","required":true},
         {"code":"netQuantity","label":"Net quantity","type":"text","required":true},
         {"code":"consumerCare","label":"Consumer care contact","type":"long-text","required":true},
         {"code":"countryOfOrigin","label":"Country of origin (imports)","type":"text","required":false},
         {"code":"dimensions","label":"Dimensions","type":"text","required":false}]
        """;

    public static IReadOnlyList<ComplianceProfile> All { get; } =
    [
        new() { Code = ComplianceProfileCode.Food, Name = "Food (FSSAI)", Fields = FoodFields.ReplaceLineEndings("\n") },
        new() { Code = ComplianceProfileCode.Packaged, Name = "Packaged goods (Legal Metrology)", Fields = PackagedFields.ReplaceLineEndings("\n") },
        new() { Code = ComplianceProfileCode.Other, Name = "Other", Fields = "[]" },
    ];
}
