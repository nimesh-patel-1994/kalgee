using System.Net.Mail;
using System.Text.Json.Serialization;

using FluentValidation;

using Kalgee.Domain.Sales;

namespace Kalgee.Application.Sales;

/// <summary>How the user means to send the link; email has its own operation.</summary>
public enum ShareRequestChannel
{
    [JsonStringEnumMemberName("link")]
    Link,

    [JsonStringEnumMemberName("whatsapp")]
    Whatsapp,

    [JsonStringEnumMemberName("sms")]
    Sms,
}

public sealed record InvoiceShareLinkCreate
{
    public required ShareRequestChannel Channel { get; init; }

    public string? Mobile { get; init; }

    public int? ExpiresInDays { get; init; }
}

public sealed record InvoiceEmailRequest
{
    public string? To { get; init; }

    public int? ExpiresInDays { get; init; }
}

public record InvoiceShareLinkDto(Guid Id, ShareChannel Channel, DateTimeOffset CreatedAt, DateTimeOffset ExpiresAt, int OpenCount)
{
    public string? Recipient { get; init; }

    public DateTimeOffset? RevokedAt { get; init; }

    public DateTimeOffset? LastOpenedAt { get; init; }
}

/// <summary>The only answer that carries the token.</summary>
public sealed record InvoiceShareLinkCreatedDto(
    Guid Id, ShareChannel Channel, DateTimeOffset CreatedAt, DateTimeOffset ExpiresAt, int OpenCount, Uri Url, string Message)
    : InvoiceShareLinkDto(Id, Channel, CreatedAt, ExpiresAt, OpenCount)
{
    public Uri? WhatsappUrl { get; init; }

#pragma warning disable CA1056 // the contract gives it as text
    public string? SmsUri { get; init; }
#pragma warning restore CA1056

    /// <summary>A record prints its members; the link and what holds it stay out of logs.</summary>
    public override string ToString() => $"InvoiceShareLinkCreated {Id}";
}

public sealed record InvoiceEmailResultDto(InvoiceShareLinkDto ShareLink, bool Sent);

public sealed class InvoiceShareLinkCreateValidator : AbstractValidator<InvoiceShareLinkCreate>
{
    public InvoiceShareLinkCreateValidator()
    {
        RuleFor(r => r.Channel).IsInEnum();
        RuleFor(r => r.Mobile).Matches(CustomerWriteRequestValidator.MobilePattern).WithMessage(CustomerWriteRequestValidator.MobileMessage)
            .When(r => !string.IsNullOrWhiteSpace(r.Mobile));
        RuleFor(r => r.ExpiresInDays).InclusiveBetween(1, InvoiceShareLink.MaxDays);
    }
}

public sealed class InvoiceEmailRequestValidator : AbstractValidator<InvoiceEmailRequest>
{
    public InvoiceEmailRequestValidator()
    {
        RuleFor(r => r.To)
            .Must(to => MailAddress.TryCreate(to, out var address) && address.Address == to).WithMessage("Enter a valid email address.")
            .MaximumLength(Customer.MaxEmailLength)
            .When(r => !string.IsNullOrWhiteSpace(r.To));
        RuleFor(r => r.ExpiresInDays).InclusiveBetween(1, InvoiceShareLink.MaxDays);
    }
}
