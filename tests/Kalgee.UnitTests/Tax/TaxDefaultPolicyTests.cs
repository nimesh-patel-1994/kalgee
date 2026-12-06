using Kalgee.Domain.Tax;

namespace Kalgee.UnitTests.Tax;

/// <summary>Which products follow a change of the default (TS-014 step 5, AC WB-1.3.3 #1 at the level of the rule).</summary>
[Trait("Batch", "WB-1.3.3")]
[Trait("Scenario", "BE-T-144")]
public sealed class TaxDefaultPolicyTests
{
    [Fact]
    public void Apply_ChangesOnlyTheProductsOnTheDefault()
    {
        var onDefault = new ProductTax(Guid.NewGuid(), new GstRates(6m, 6m, 12m), OnDefault: true);
        var own = new ProductTax(Guid.NewGuid(), new GstRates(2.5m, 2.5m, 5m), OnDefault: false);
        var newDefault = new GstRates(9m, 9m, 18m);

        var changed = TaxDefaultPolicy.Apply([onDefault, own], newDefault);

        Assert.Equal([onDefault with { Rates = newDefault }], changed);
    }
}
