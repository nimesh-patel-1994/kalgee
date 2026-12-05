using System.Text.Json.Serialization;

using FluentValidation;

using Kalgee.Application.Common;
using Kalgee.Application.Companies;
using Kalgee.Domain.CompanySetup;

namespace Kalgee.Application.CompanySetup;

// Shapes of the Master Configuration operations in docs/api-contract.yaml.

/// <summary>Contract schema <c>CaEmail</c>.</summary>
public sealed record CaEmailDto
{
    public required string Address { get; init; }

    public bool Cc { get; init; }
}

/// <summary>Contract schema <c>MasterConfigurationSettings</c>: the non-secret fields, also as they are stored. Empty ones are left out.</summary>
public sealed record MasterConfigurationSettingsDto
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Provider { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? SenderId { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Host { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? Port { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? FromAddress { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Username { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Domain { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? CaName { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? FirmName { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? CaMobile { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<CaEmailDto>? CaEmails { get; init; }

    /// <summary>The three rates are read-only: they come from the tax defaults.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public decimal? CgstRate { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public decimal? SgstRate { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public decimal? IgstRate { get; init; }

    /// <summary>Texts trimmed, and empty texts and lists left out.</summary>
    public MasterConfigurationSettingsDto Normalized() => this with
    {
        Provider = Provider.TrimToNull(),
        SenderId = SenderId.TrimToNull(),
        Host = Host.TrimToNull(),
        FromAddress = FromAddress.TrimToNull(),
        Username = Username.TrimToNull(),
        Domain = Domain.TrimToNull(),
        CaName = CaName.TrimToNull(),
        FirmName = FirmName.TrimToNull(),
        CaMobile = CaMobile.TrimToNull(),
        CaEmails = CaEmails is { Count: > 0 } emails ? [.. emails.Select(e => e with { Address = e.Address.Trim() })] : null,
    };

    /// <summary>The contract names of the fields that hold something.</summary>
    public IEnumerable<string> PresentFields() =>
        new (string Name, object? Value)[]
        {
            ("provider", Provider), ("senderId", SenderId), ("host", Host), ("port", Port), ("fromAddress", FromAddress),
            ("username", Username), ("domain", Domain), ("caName", CaName), ("firmName", FirmName), ("caMobile", CaMobile),
            (FeatureCatalogue.CaEmailsField, CaEmails), ("cgstRate", CgstRate), ("sgstRate", SgstRate), ("igstRate", IgstRate),
        }
        .Where(f => f.Value is not null)
        .Select(f => f.Name);

    /// <summary>The fields that count as filled: the CA addresses need one that is not a copy.</summary>
    public IReadOnlyCollection<string> FilledFields() =>
        [.. PresentFields().Where(f => f != FeatureCatalogue.CaEmailsField || CaEmails!.Any(e => !e.Cc))];
}

/// <summary>Contract schema <c>FeatureSecretState</c>: whether a key is saved and its last characters, never the key.</summary>
public sealed record FeatureSecretStateDto(FeatureSecretName Name, bool Configured, bool Required)
{
    public string? Last4 { get; init; }
}

/// <summary>Contract schema <c>FeatureSecretWrite</c>. A class, so that printing it never shows the value.</summary>
public sealed class FeatureSecretWriteDto
{
    public required FeatureSecretName Name { get; init; }

    public required string Value { get; init; }
}

/// <summary>Contract schema <c>MasterConfigurationFeature</c>.</summary>
public sealed record MasterConfigurationFeatureDto(
    FeatureCode Code,
    FeatureGroup Group,
    string Name,
    bool Enabled,
    bool Active,
    bool Editable,
    MasterConfigurationSettingsDto Settings,
    IReadOnlyList<FeatureSecretStateDto> Secrets,
    long Version)
{
    public FeatureInactiveReason? InactiveReason { get; init; }

    public IReadOnlyList<string> Missing { get; init; } = [];

    public DateTimeOffset? UpdatedAt { get; init; }
}

/// <summary>Contract schema <c>MasterConfiguration</c>.</summary>
public sealed record MasterConfigurationDto(IReadOnlyList<MasterConfigurationFeatureDto> Features, bool SecretStoreConfigured, bool EcommerceInPlan);

/// <summary>
/// Contract schema <c>MasterConfigurationFeatureUpdate</c>. Settings that are sent replace the saved ones; left out they stay. Only the
/// keys to add or replace are sent.
/// </summary>
public sealed record MasterConfigurationFeatureUpdateRequest
{
    public required bool Enabled { get; init; }

    public MasterConfigurationSettingsDto? Settings { get; init; }

    public IReadOnlyList<FeatureSecretWriteDto>? Secrets { get; init; }

    public required long Version { get; init; }
}

public sealed class MasterConfigurationSettingsValidator : AbstractValidator<MasterConfigurationSettingsDto>
{
    private const string HostName = @"^(?=.{1,253}\z)(?:[A-Za-z0-9](?:[A-Za-z0-9-]{0,61}[A-Za-z0-9])?\.)+[A-Za-z][A-Za-z0-9-]{0,61}[A-Za-z0-9]\z";

    public MasterConfigurationSettingsValidator()
    {
        RuleFor(s => s.Provider).MaximumLength(50);
        RuleFor(s => s.SenderId).MaximumLength(50);
        RuleFor(s => s.Host).MaximumLength(200);
        RuleFor(s => s.Port).InclusiveBetween(1, 65535);
        RuleFor(s => s.FromAddress).ValidEmail().MaximumLength(254).When(s => !string.IsNullOrWhiteSpace(s.FromAddress));
        RuleFor(s => s.Username).MaximumLength(200);
        RuleFor(s => s.Domain).Matches(HostName).WithMessage("Enter a host name, for example shop.example.com.")
            .When(s => !string.IsNullOrWhiteSpace(s.Domain));
        RuleFor(s => s.CaName).MaximumLength(120);
        RuleFor(s => s.FirmName).MaximumLength(200);
        RuleFor(s => s.CaMobile).ValidPhone().When(s => !string.IsNullOrWhiteSpace(s.CaMobile));
        RuleFor(s => s.CaEmails)
            .Must(emails => emails!.Count <= 5 && emails.All(e => e is not null) && (emails.Count == 0 || emails.Any(e => e is { Cc: false })))
            .WithMessage("Enter 1 to 5 addresses, at least one of them not a copy.")
            .When(s => s.CaEmails is not null);
        RuleForEach(s => s.CaEmails).ChildRules(email => email.RuleFor(e => e.Address).ValidEmail().MaximumLength(254));
    }
}

public sealed class MasterConfigurationFeatureUpdateRequestValidator : AbstractValidator<MasterConfigurationFeatureUpdateRequest>
{
    public MasterConfigurationFeatureUpdateRequestValidator()
    {
        RuleFor(r => r.Version).GreaterThanOrEqualTo(0);
        RuleFor(r => r.Settings!).SetValidator(new MasterConfigurationSettingsValidator()).When(r => r.Settings is not null);
        RuleFor(r => r.Secrets)
            .Must(keys => keys!.Count <= 3 && keys.All(k => k is not null) && keys.Select(k => k.Name).Distinct().Count() == keys.Count)
            .WithMessage("Send at most 3 keys, each once.")
            .When(r => r.Secrets is not null);
        // The message never repeats the value.
        RuleForEach(r => r.Secrets).ChildRules(key => key.RuleFor(k => k.Value)
            .Must(value => value is { Length: >= 4 and <= 500 })
            .WithMessage("Enter a value of 4 to 500 characters."));
    }
}
