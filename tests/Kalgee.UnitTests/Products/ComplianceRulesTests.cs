using Kalgee.Domain.Platform;
using Kalgee.Domain.Products;

namespace Kalgee.UnitTests.Products;

/// <summary>The values a category's compliance profile asks of a product (TS-016 step 6, REQ-083, OQ-38).</summary>
[Trait("Batch", "WB-1.4.1")]
[Trait("Scenario", "BE-T-151")]
public sealed class ComplianceRulesTests
{
    private static IReadOnlyList<ComplianceField> Fields(ComplianceProfileCode code) =>
        ComplianceField.ParseAll(ComplianceProfiles.All.Single(p => p.Code == code).Fields);

    private static Dictionary<string, string?> FoodValues() => new()
    {
        ["vegStatus"] = "Vegetarian",
        ["ingredients"] = "Oats",
        ["nutrition"] = "Energy 450 kcal",
        ["allergens"] = "Gluten",
        ["storage"] = "Cool and dry",
        ["manufacturer"] = "Sample Foods",
        ["genericName"] = "Biscuit",
        ["netQuantity"] = "200 g",
        ["consumerCare"] = "care@example.test",
    };

    [Fact]
    public void Food_AsksForTheFssaiAndTheLegalMetrologyFields()
    {
        var required = Fields(ComplianceProfileCode.Food).Where(f => f.Required).Select(f => f.Code).Order();

        Assert.Equal(FoodValues().Keys.Order(), required);
        Assert.Empty(ComplianceRules.Validate(Fields(ComplianceProfileCode.Food), FoodValues()));
    }

    [Theory]
    [InlineData("vegStatus")]
    [InlineData("ingredients")]
    [InlineData("nutrition")]
    [InlineData("allergens")]
    [InlineData("storage")]
    [InlineData("manufacturer")]
    [InlineData("genericName")]
    [InlineData("netQuantity")]
    [InlineData("consumerCare")]
    public void AMissingRequiredField_IsReportedUnderItsCode(string code)
    {
        var values = FoodValues();
        values[code] = "  ";

        var errors = ComplianceRules.Validate(Fields(ComplianceProfileCode.Food), values);

        Assert.Equal(["compliance." + code], errors.Keys);
    }

    [Fact]
    public void Packaged_NeedsLegalMetrology_ButNotTheDimensions()
    {
        var fields = Fields(ComplianceProfileCode.Packaged);
        var values = FoodValues().Where(v => v.Key is "manufacturer" or "genericName" or "netQuantity" or "consumerCare").ToDictionary(v => v.Key, v => v.Value);

        Assert.Empty(ComplianceRules.Validate(fields, values));
        Assert.Contains(fields, f => f is { Code: "dimensions", Required: false });
    }

    [Fact]
    public void Other_AsksForNothing_AndRefusesAnyValue()
    {
        var fields = Fields(ComplianceProfileCode.Other);

        Assert.Empty(ComplianceRules.Validate(fields, new Dictionary<string, string?>()));
        Assert.Equal(["compliance.vegStatus"], ComplianceRules.Validate(fields, new Dictionary<string, string?> { ["vegStatus"] = "Vegetarian" }).Keys);
    }

    [Fact]
    public void AChoiceAndTheLengthsAreChecked()
    {
        var values = FoodValues();
        values["vegStatus"] = "Sometimes";
        values["genericName"] = new string('x', ComplianceRules.MaxTextLength + 1);
        values["ingredients"] = new string('x', ComplianceRules.MaxLongTextLength + 1);

        var errors = ComplianceRules.Validate(Fields(ComplianceProfileCode.Food), values);

        Assert.Equal(["compliance.genericName", "compliance.ingredients", "compliance.vegStatus"], errors.Keys.Order());
    }
}
