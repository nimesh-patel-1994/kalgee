using System.Text.Json.Serialization;

using FluentValidation;

using Kalgee.Domain.Sales;

namespace Kalgee.Application.Sales;

// Shapes of the offline sync operation in docs/api-contract.yaml (TS-032 step 8).

/// <summary>What identifies a queued invoice: the phone's own id, its provisional number and its clock (stored, never trusted).</summary>
public sealed record SalesSyncOrigin(Guid ClientId, string? ProvisionalNumber, DateTimeOffset DeviceCreatedAt);

/// <summary>What a queued item is (contract <c>SalesSyncItem.kind</c>): only invoices in PH-2, stock scans are lookups (OQ-87).</summary>
public enum SalesSyncKind
{
    [JsonStringEnumMemberName("sales-invoice")]
    SalesInvoice,
}

/// <summary>Contract schema <c>SalesSyncItem</c>.</summary>
public sealed record SalesSyncItemRequest
{
    public required SalesSyncKind Kind { get; init; }

    public required Guid ClientId { get; init; }

    public string? ProvisionalNumber { get; init; }

    public required DateTimeOffset DeviceCreatedAt { get; init; }

    public required SalesInvoiceRequest Invoice { get; init; }
}

/// <summary>Contract schema <c>SalesSyncRequest</c>.</summary>
public sealed record SalesSyncRequest
{
    public const int MaxItems = 50;

    public const int MaxDeviceLabelLength = 60;

    public const int MaxProvisionalNumberLength = 30;

    public string? DeviceLabel { get; init; }

    public required IReadOnlyList<SalesSyncItemRequest> Items { get; init; }
}

/// <summary>The problem of a refused item: the members of the contract's <c>Problem</c> (RFC 7807), without internals.</summary>
public sealed record SyncProblemDto(string Type, string Title, int Status, string Code, string TraceId)
{
    public string? Detail { get; init; }

    /// <summary>Not used: an item has no address of its own; the member is part of the contract's <c>Problem</c>.</summary>
    public string? Instance { get; init; }

    public IReadOnlyDictionary<string, string[]>? Errors { get; init; }

    /// <summary>Further members the contract names for the code, for example <c>lineIndex</c> or <c>available</c>.</summary>
    [JsonExtensionData]
    public IDictionary<string, object>? Extensions { get; init; }
}

/// <summary>Contract schema <c>SalesSyncResult</c>.</summary>
public sealed record SalesSyncResultDto(Guid ClientId, SyncOutcome Result)
{
    public Guid? SalesInvoiceId { get; init; }

    public string? Number { get; init; }

    public DateTimeOffset? CreatedAt { get; init; }

    public DateTimeOffset? DeviceCreatedAt { get; init; }

    public string? Code { get; init; }

    public SyncProblemDto? Problem { get; init; }
}

public sealed record SalesSyncResponse(IReadOnlyList<SalesSyncResultDto> Results);

public sealed class SalesSyncRequestValidator : AbstractValidator<SalesSyncRequest>
{
    public SalesSyncRequestValidator()
    {
        RuleFor(r => r.DeviceLabel).MaximumLength(SalesSyncRequest.MaxDeviceLabelLength);
        RuleFor(r => r.Items).Must(i => i is { Count: >= 1 and <= SalesSyncRequest.MaxItems }).WithMessage("Send 1 to 50 invoices.");
        RuleForEach(r => r.Items).NotNull().ChildRules(item =>
        {
            item.RuleFor(i => i.ClientId).NotEmpty();
            item.RuleFor(i => i.ProvisionalNumber).MaximumLength(SalesSyncRequest.MaxProvisionalNumberLength);
            item.RuleFor(i => i.Invoice).NotNull();
        });
    }
}
