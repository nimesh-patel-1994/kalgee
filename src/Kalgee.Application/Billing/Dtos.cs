using System.Text.Json;
using System.Text.Json.Serialization;

using Kalgee.Domain.Billing;

namespace Kalgee.Application.Billing;

// Shapes of the platform settings and subscription invoice operations in docs/api-contract.yaml.

/// <summary>Also the stored form of the <c>billing</c> section.</summary>
public sealed record BillingSettingsDto(string LegalName, string Gstin, string Address, string Sac, decimal TaxRate, string InvoicePrefix);

public sealed record EmailSettingsDto(string Host, int Port, string From, string? User = null);

#pragma warning disable CA1054, CA1056 // text as the contract has it
public sealed record ProviderSettingsDto(string Provider, string? SenderId = null, string? BaseUrl = null);
#pragma warning restore CA1054, CA1056

public sealed record TaxTemplateDto(string Name, decimal Rate);

public enum StorageProvider
{
    Local,
}

public enum SecretName
{
    [JsonStringEnumMemberName("smtpPassword")]
    SmtpPassword,

    [JsonStringEnumMemberName("smsApiKey")]
    SmsApiKey,

    [JsonStringEnumMemberName("whatsappApiKey")]
    WhatsappApiKey,

    [JsonStringEnumMemberName("bankVerificationApiKey")]
    BankVerificationApiKey,

    [JsonStringEnumMemberName("razorpayKeyId")]
    RazorpayKeyId,

    [JsonStringEnumMemberName("razorpayKeySecret")]
    RazorpayKeySecret,

    [JsonStringEnumMemberName("razorpayWebhookSecret")]
    RazorpayWebhookSecret,
}

/// <summary>The spelling of a secret in the contract and the secret store.</summary>
public static class SecretNames
{
    public static string Of(SecretName name) => JsonNamingPolicy.CamelCase.ConvertName(name.ToString());
}

/// <summary>Write only; the value never appears in text made from this record.</summary>
public sealed record SecretWriteDto(SecretName Name, string Value)
{
    public override string ToString() => $"{Name}: ***";
}

public sealed record SecretStateDto(SecretName Name, bool Configured, string? Last4 = null);

/// <summary>The sections that are sent are saved; the others stay.</summary>
public sealed record PlatformSettingsUpdateRequest(
    long Version,
    BillingSettingsDto? Billing = null,
    EmailSettingsDto? Email = null,
    ProviderSettingsDto? Sms = null,
    ProviderSettingsDto? Whatsapp = null,
    StorageProvider? StorageProvider = null,
    ProviderSettingsDto? BankVerification = null,
    IReadOnlyList<TaxTemplateDto>? TaxTemplates = null,
    int? RetentionDays = null,
    IReadOnlyList<SecretWriteDto>? Secrets = null);

/// <summary>A section that was never saved is left out.</summary>
public sealed record PlatformSettingsDto(IReadOnlyList<SecretStateDto> Secrets, long Version)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public BillingSettingsDto? Billing { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public EmailSettingsDto? Email { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ProviderSettingsDto? Sms { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ProviderSettingsDto? Whatsapp { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public StorageProvider? StorageProvider { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ProviderSettingsDto? BankVerification { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<TaxTemplateDto>? TaxTemplates { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? RetentionDays { get; init; }

    /// <summary>True when a bank verification provider and its key are saved.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? BankVerificationConfigured { get; init; }
}

public sealed record InvoiceListQuery(int? Page, int? PageSize, string? Q, Guid? CompanyId, string? Status);

public sealed record IssueInvoiceRequest(Guid CompanyId, DateOnly PeriodStart);

public sealed record SubscriptionInvoiceDto(
    Guid Id,
    Guid CompanyId,
    string CompanyName,
    string Number,
    DateOnly IssueDate,
    DateOnly PeriodStart,
    DateOnly PeriodEnd,
    decimal TaxableValue,
    decimal Cgst,
    decimal Sgst,
    decimal Igst,
    decimal Total,
    InvoiceStatus Status)
{
    public string? SupplierGstin { get; init; }

    public string? RecipientGstin { get; init; }

    public string? PlaceOfSupply { get; init; }

    public string? Sac { get; init; }

    public decimal TaxRate { get; init; }

    public DateTimeOffset? PaidAt { get; init; }

    public static SubscriptionInvoiceDto From(SubscriptionInvoice invoice)
    {
        ArgumentNullException.ThrowIfNull(invoice);
        return new SubscriptionInvoiceDto(
            invoice.Id, invoice.CompanyId, invoice.Recipient.Name, invoice.Number, invoice.IssueDate, invoice.PeriodStart, invoice.PeriodEnd,
            invoice.TaxableValue, invoice.Cgst, invoice.Sgst, invoice.Igst, invoice.Total, invoice.Status)
        {
            SupplierGstin = invoice.Supplier.Gstin,
            RecipientGstin = invoice.Recipient.Gstin,
            PlaceOfSupply = invoice.PlaceOfSupply,
            Sac = invoice.Sac,
            TaxRate = invoice.TaxRate,
            PaidAt = invoice.PaidAt,
        };
    }
}

public sealed record ManualPaymentRequest(ManualPaymentMethod Method, string Reference, DateOnly PaidOn, decimal Amount);

public sealed record SubscriptionPaymentDto(Guid Id, Guid InvoiceId, string InvoiceNumber, PaymentChannel Channel, PaymentStatus Status, decimal Amount)
{
    public string? Method { get; init; }

    public string? Reference { get; init; }

    public DateTimeOffset? PaidAt { get; init; }

    public static SubscriptionPaymentDto From(SubscriptionPayment payment, string invoiceNumber)
    {
        ArgumentNullException.ThrowIfNull(payment);
        return new SubscriptionPaymentDto(payment.Id, payment.InvoiceId, invoiceNumber, payment.Channel, payment.Status, payment.Amount)
        {
            Method = payment.ManualMethod is { } method ? PaymentMethodText.Of(method) : null,
            Reference = payment.Reference,
            PaidAt = payment.PaidAt,
        };
    }
}

/// <summary>What the browser checkout needs; the amount is the server's.</summary>
public sealed record RazorpayOrderDto(string OrderId, string KeyId, long AmountPaise, string Currency, string InvoiceNumber);

/// <summary>A rendered invoice file.</summary>
#pragma warning disable CA1819 // the bytes of a rendered file
public sealed record InvoiceFile(byte[] Content, string FileName);
#pragma warning restore CA1819
