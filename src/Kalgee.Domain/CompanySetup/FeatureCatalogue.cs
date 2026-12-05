using System.Text.Json.Serialization;

namespace Kalgee.Domain.CompanySetup;

/// <summary>The features of the Master Configuration (REQ-060). The order is that of the contract enum; the table order is <see cref="FeatureCatalogue.All"/>.</summary>
public enum FeatureCode
{
    Whatsapp,
    Sms,
    Email,
    StoreRazorpay,
    Cod,
    CustomDomain,
    ProductionRmc,
    DefaultTax,
    CaMonthlyPack,
    CaIncludeSalary,
    Payroll,
    EcommerceSettings,
}

public enum FeatureGroup
{
    Messaging,
    Payments,
    Website,
    Modules,
    Tax,
    Ca,
}

public enum FeatureSecretName
{
    [JsonStringEnumMemberName("apiKey")]
    ApiKey,

    [JsonStringEnumMemberName("password")]
    Password,

    [JsonStringEnumMemberName("keyId")]
    KeyId,

    [JsonStringEnumMemberName("keySecret")]
    KeySecret,

    [JsonStringEnumMemberName("webhookSecret")]
    WebhookSecret,
}

/// <summary>
/// One feature: the non-secret fields it takes (by their contract names), which of them it needs, the keys it needs, and whether the
/// plan must include eCommerce.
/// </summary>
public sealed record FeatureDefinition(FeatureCode Code, FeatureGroup Group, string Name)
{
    public IReadOnlyList<string> Fields { get; init; } = [];

    public IReadOnlyList<string> RequiredFields { get; init; } = [];

    /// <summary>Every key is required.</summary>
    public IReadOnlyList<FeatureSecretName> Keys { get; init; } = [];

    public bool NeedsEcommerce { get; init; }

    /// <summary>False for the default company tax, which is set with the tax defaults (OQ-22).</summary>
    public bool Editable => Code != FeatureCode.DefaultTax;
}

/// <summary>The static catalogue of TS-012 step 6, in the order of the table.</summary>
public static class FeatureCatalogue
{
    public const string CaEmailsField = "caEmails";

    public static IReadOnlyList<FeatureDefinition> All { get; } =
    [
        new(FeatureCode.Whatsapp, FeatureGroup.Messaging, "WhatsApp")
        {
            Fields = ["provider", "senderId"],
            RequiredFields = ["provider", "senderId"],
            Keys = [FeatureSecretName.ApiKey],
        },
        new(FeatureCode.Sms, FeatureGroup.Messaging, "SMS")
        {
            Fields = ["provider", "senderId"],
            RequiredFields = ["provider", "senderId"],
            Keys = [FeatureSecretName.ApiKey],
        },
        new(FeatureCode.Email, FeatureGroup.Messaging, "Email")
        {
            Fields = ["host", "port", "fromAddress", "username"],
            RequiredFields = ["host", "port", "fromAddress"],
            Keys = [FeatureSecretName.Password],
        },
        new(FeatureCode.StoreRazorpay, FeatureGroup.Payments, "Store Razorpay payments")
        {
            Keys = [FeatureSecretName.KeyId, FeatureSecretName.KeySecret, FeatureSecretName.WebhookSecret],
            NeedsEcommerce = true,
        },
        new(FeatureCode.Cod, FeatureGroup.Payments, "Cash on delivery") { NeedsEcommerce = true },
        new(FeatureCode.CustomDomain, FeatureGroup.Website, "Custom domain")
        {
            Fields = ["domain"],
            RequiredFields = ["domain"],
            NeedsEcommerce = true,
        },
        new(FeatureCode.EcommerceSettings, FeatureGroup.Website, "eCommerce settings") { NeedsEcommerce = true },
        new(FeatureCode.ProductionRmc, FeatureGroup.Modules, "Production / RMC"),
        new(FeatureCode.Payroll, FeatureGroup.Modules, "Payroll"),
        new(FeatureCode.DefaultTax, FeatureGroup.Tax, "Default company tax"),
        new(FeatureCode.CaMonthlyPack, FeatureGroup.Ca, "Monthly CA pack")
        {
            Fields = ["caName", "firmName", "caMobile", CaEmailsField],
            RequiredFields = ["caName", "firmName", "caMobile", CaEmailsField],
        },
        new(FeatureCode.CaIncludeSalary, FeatureGroup.Ca, "Include salary in the CA pack"),
    ];

    public static FeatureDefinition Of(FeatureCode code) => All.Single(f => f.Code == code);
}
