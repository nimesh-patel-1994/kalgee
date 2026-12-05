using Kalgee.Application.CompanySetup;
using Kalgee.Domain.CompanySetup;

namespace Kalgee.UnitTests.CompanySetup;

/// <summary>The active rule of the Master Configuration (TS-012 steps 6 and 7) and the key format checks.</summary>
[Trait("Batch", "WB-1.3.1")]
[Trait("Scenario", "BE-T-137")]
public sealed class FeatureStateTests
{
    public static TheoryData<FeatureCode> Switchable => [.. FeatureCatalogue.All.Where(f => f.Editable).Select(f => f.Code)];

    [Theory]
    [MemberData(nameof(Switchable))]
    public void EveryFeature_FollowsTheFirstRuleThatApplies(FeatureCode code)
    {
        var feature = FeatureCatalogue.Of(code);
        string[] fields = [.. feature.RequiredFields];
        FeatureSecretName[] keys = [.. feature.Keys];

        Expect(FeatureState.Evaluate(feature, false, true, fields, keys), FeatureInactiveReason.SwitchedOff);
        Expect(
            FeatureState.Evaluate(feature, true, false, fields, keys),
            feature.NeedsEcommerce ? FeatureInactiveReason.NotInPlan : null);
        if (fields.Length > 0)
        {
            Expect(FeatureState.Evaluate(feature, true, true, [], []), FeatureInactiveReason.FieldsNeeded, fields);
        }

        if (keys.Length > 0)
        {
            Expect(
                FeatureState.Evaluate(feature, true, true, fields, []),
                FeatureInactiveReason.KeysNeeded,
                [.. keys.Select(MasterConfigurationEntry.NameOf)]);
            Expect(
                FeatureState.Evaluate(feature, true, true, fields, keys[1..]),
                FeatureInactiveReason.KeysNeeded,
                MasterConfigurationEntry.NameOf(keys[0]));
        }

        Expect(FeatureState.Evaluate(feature, true, true, fields, keys), null);
    }

    [Fact]
    public void TheDefaultTax_IsManagedElsewhere_AndActiveOnlyWithSavedDefaults()
    {
        Assert.False(FeatureCatalogue.Of(FeatureCode.DefaultTax).Editable);
        Expect(FeatureState.OfDefaultTax(false), FeatureInactiveReason.NotSet);
        Expect(FeatureState.OfDefaultTax(true), null);
    }

    [Fact]
    public void TheCatalogue_HoldsEveryFeatureOnce_WithTheTableNames()
    {
        Assert.Equal(Enum.GetValues<FeatureCode>().Order(), FeatureCatalogue.All.Select(f => f.Code).Order());
        Assert.Equal("store_razorpay.webhookSecret", MasterConfigurationEntry.SecretNameOf(FeatureCode.StoreRazorpay, FeatureSecretName.WebhookSecret));
        Assert.Equal(
            [FeatureCode.StoreRazorpay, FeatureCode.Cod, FeatureCode.CustomDomain, FeatureCode.EcommerceSettings],
            FeatureCatalogue.All.Where(f => f.NeedsEcommerce).Select(f => f.Code));
    }

    [Theory]
    [InlineData(FeatureSecretName.KeyId, "rzp_test_sample123", true)]
    [InlineData(FeatureSecretName.KeyId, "rzp_live_sample123", true)]
    [InlineData(FeatureSecretName.KeyId, "sample_key_id_123", false)]
    [InlineData(FeatureSecretName.KeyId, "rzp_test_ sample", false)]
    [InlineData(FeatureSecretName.KeySecret, "sample-value", true)]
    [InlineData(FeatureSecretName.KeySecret, "short12", false)]
    [InlineData(FeatureSecretName.KeySecret, "sample value", false)]
    public void RazorpayKeys_AreCheckedByFormatOnly(FeatureSecretName name, string value, bool accepted)
    {
        var error = new StoreRazorpayKeyValidator().Check(name, value);

        Assert.Equal(accepted, error is null);
        Assert.DoesNotContain(value, error ?? string.Empty, StringComparison.Ordinal);
    }

    private static void Expect(FeatureState state, FeatureInactiveReason? reason, params string[] missing)
    {
        Assert.Equal((reason is null, reason), (state.Active, state.Reason));
        Assert.Equal(missing, state.Missing);
    }
}
