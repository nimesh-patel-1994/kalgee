using System.Text.Json;

using Kalgee.Domain.Common;

namespace Kalgee.Domain.CompanySetup;

/// <summary>
/// The switch and the non-secret fields of one feature of one company (TS-012 step 8); the row is made by the first save. Keys are
/// never here: they are secrets of the company.
/// </summary>
public sealed class MasterConfigurationEntry : AuditedEntity, ITenantOwned
{
    public Guid CompanyId { get; set; }

    public FeatureCode FeatureCode { get; set; }

    public bool Enabled { get; set; }

    /// <summary>The non-secret fields as a JSON object.</summary>
    public string Settings { get; set; } = "{}";

    /// <summary>The name of a key as the contract writes it, for example <c>apiKey</c>.</summary>
    public static string NameOf(FeatureSecretName key) => JsonNamingPolicy.CamelCase.ConvertName(key.ToString());

    /// <summary>The code of a feature as the contract writes it, for example <c>store_razorpay</c>.</summary>
    public static string CodeOf(FeatureCode feature) => JsonNamingPolicy.SnakeCaseLower.ConvertName(feature.ToString());

    /// <summary>The name of a company secret of a feature: <c>&lt;featureCode&gt;.&lt;keyName&gt;</c>.</summary>
    public static string SecretNameOf(FeatureCode feature, FeatureSecretName key) => $"{CodeOf(feature)}.{NameOf(key)}";
}
