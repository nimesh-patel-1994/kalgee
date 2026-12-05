using System.Text.Json.Serialization;

namespace Kalgee.Domain.CompanySetup;

public enum FeatureInactiveReason
{
    [JsonStringEnumMemberName("switched-off")]
    SwitchedOff,

    [JsonStringEnumMemberName("keys-needed")]
    KeysNeeded,

    [JsonStringEnumMemberName("fields-needed")]
    FieldsNeeded,

    [JsonStringEnumMemberName("not-in-plan")]
    NotInPlan,

    [JsonStringEnumMemberName("not-set")]
    NotSet,
}

/// <summary>Whether a feature works, and if not why (TS-012 step 7). Evaluated on every read, never stored.</summary>
/// <param name="Reason">Null when active.</param>
/// <param name="Missing">The names of the missing fields or keys.</param>
public sealed record FeatureState(bool Active, FeatureInactiveReason? Reason, IReadOnlyList<string> Missing)
{
    private static readonly FeatureState On = new(true, null, []);

    /// <summary>The first rule that applies wins.</summary>
    /// <param name="filledFields">The fields of the feature that hold a usable value.</param>
    /// <param name="savedKeys">The keys saved for the feature.</param>
    public static FeatureState Evaluate(
        FeatureDefinition feature,
        bool enabled,
        bool ecommerceInPlan,
        IReadOnlyCollection<string> filledFields,
        IReadOnlyCollection<FeatureSecretName> savedKeys)
    {
        ArgumentNullException.ThrowIfNull(feature);
        ArgumentNullException.ThrowIfNull(filledFields);
        ArgumentNullException.ThrowIfNull(savedKeys);
        if (!enabled)
        {
            return Off(FeatureInactiveReason.SwitchedOff);
        }

        if (feature.NeedsEcommerce && !ecommerceInPlan)
        {
            return Off(FeatureInactiveReason.NotInPlan);
        }

        var fields = feature.RequiredFields.Where(f => !filledFields.Contains(f)).ToList();
        if (fields.Count > 0)
        {
            return new(false, FeatureInactiveReason.FieldsNeeded, fields);
        }

        var keys = feature.Keys.Where(k => !savedKeys.Contains(k)).ToList();
        return keys.Count > 0 ? KeysNeeded(keys) : On;
    }

    /// <summary>The default company tax has no switch: it is active once the tax defaults are saved.</summary>
    public static FeatureState OfDefaultTax(bool defaultsSaved) => defaultsSaved ? On : Off(FeatureInactiveReason.NotSet);

    public static FeatureState KeysNeeded(IEnumerable<FeatureSecretName> keys) =>
        new(false, FeatureInactiveReason.KeysNeeded, [.. keys.Select(MasterConfigurationEntry.NameOf)]);

    private static FeatureState Off(FeatureInactiveReason reason) => new(false, reason, []);
}
