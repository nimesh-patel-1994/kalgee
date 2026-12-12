using FluentValidation;

using Kalgee.Domain.Alerts;
using Kalgee.Domain.Stock;

namespace Kalgee.Application.Stock;

// Shapes of the stock-in, wastage, threshold, expiry, valuation and alert operations in docs/api-contract.yaml (TS-018, TS-019).

/// <summary>Contract schema <c>StockReceiptRequest</c>.</summary>
public sealed record StockReceiptRequest
{
    public required Guid StockItemId { get; init; }

    public required IReadOnlyList<HoldingInput> Lines { get; init; }
}

/// <summary>Contract schema <c>WastageRequest</c>.</summary>
public sealed record WastageRequest
{
    public required Guid StockItemId { get; init; }

    public required WastageReason Reason { get; init; }

    public required decimal Quantity { get; init; }

    public string? Note { get; init; }

    public Guid? HoldingId { get; init; }
}

/// <summary>Contract schema <c>StockThresholdsUpdate</c>.</summary>
public sealed record StockThresholdsUpdate
{
    public required decimal MinStockQty { get; init; }

    public required decimal ReorderQty { get; init; }

    public required long Version { get; init; }
}

/// <summary>Contract schema <c>WastageEntry</c>; <see cref="Quantity"/> is the positive quantity removed.</summary>
public sealed record WastageEntryDto(
    Guid MovementId,
    DateTimeOffset OccurredAt,
    StockItemType ItemType,
    string ItemName,
    WastageReason Reason,
    decimal Quantity,
    string UnitCode,
    decimal Value)
{
    public Guid? AdjustmentId { get; init; }

    public decimal? UnitCost { get; init; }

    public string? HoldingNumber { get; init; }

    public string? Note { get; init; }

    public string? RecordedByName { get; init; }
}

/// <summary>Contract schema <c>ExpiryEntry</c>.</summary>
public sealed record ExpiryEntryDto(
    Guid HoldingId,
    Guid StockItemId,
    StockItemType ItemType,
    string ItemName,
    string Number,
    decimal Quantity,
    string UnitCode,
    DateOnly ExpiryDate,
    int DaysToExpiry,
    decimal ValueAtCost);

/// <summary>The value of one stock type; the selling value only of finished goods (OQ-T9).</summary>
public sealed record ValuationTotalDto(StockItemType ItemType, decimal ValueAtCost)
{
    public decimal? ValueAtSelling { get; init; }
}

public sealed record ValuationItemDto(Guid StockItemId, StockItemType ItemType, string Name, decimal OnHandQty, string UnitCode, decimal ValueAtCost)
{
    public decimal? ValueAtSelling { get; init; }
}

/// <summary>Contract schema <c>StockValuation</c>: totals over everything asked for and a page of items.</summary>
public sealed record StockValuationDto(
    IReadOnlyList<ValuationTotalDto> Totals,
    decimal TotalAtCost,
    IReadOnlyList<ValuationItemDto> Items,
    int Page,
    int PageSize,
    long TotalCount,
    bool HasNextPage)
{
    public decimal? TotalAtSelling { get; init; }
}

/// <summary>Contract schema <c>StockAlert</c>.</summary>
public sealed record StockAlertDto(
    Guid Id, AlertKind Kind, AlertStatus Status, Guid StockItemId, StockItemType ItemType, string ItemName, DateTimeOffset RaisedAt)
{
    public Guid? HoldingId { get; init; }

    public string? HoldingNumber { get; init; }

    public int? ThresholdDays { get; init; }

    /// <summary>At the time the alert was raised.</summary>
    public decimal? OnHandQty { get; init; }

    public decimal? MinStockQty { get; init; }

    public DateOnly? ExpiryDate { get; init; }

    public DateTimeOffset? AcknowledgedAt { get; init; }

    public string? AcknowledgedByName { get; init; }

    public DateTimeOffset? ResolvedAt { get; init; }
}

public sealed record WastageQuery(int? Page, int? PageSize, DateTimeOffset? From, DateTimeOffset? To, string? ItemType, string? Reason);

public sealed class StockReceiptRequestValidator : AbstractValidator<StockReceiptRequest>
{
    public StockReceiptRequestValidator()
    {
        RuleFor(r => r.Lines).Must(l => l.Count is >= 1 and <= OpeningStockRequest.MaxLines)
            .WithMessage($"Enter 1 to {OpeningStockRequest.MaxLines} lines.");
        RuleForEach(r => r.Lines).SetValidator(new HoldingInputValidator());
    }
}

public sealed class WastageRequestValidator : AbstractValidator<WastageRequest>
{
    public WastageRequestValidator()
    {
        RuleFor(r => r.Reason).IsInEnum();
        RuleFor(r => r.Quantity).Must(q => StockRules.IsValidQuantity(q, 3)).WithMessage(StockValidation.QuantityMessage);
        RuleFor(r => r.Note).MaximumLength(StockAdjustment.MaxReasonLength);
    }
}

public sealed class StockThresholdsUpdateValidator : AbstractValidator<StockThresholdsUpdate>
{
    private const string Message = "Enter a quantity from 0 to 9,999,999.999.";

    public StockThresholdsUpdateValidator()
    {
        RuleFor(r => r.MinStockQty).InclusiveBetween(0, StockRules.MaxQuantity).WithMessage(Message);
        RuleFor(r => r.ReorderQty).InclusiveBetween(0, StockRules.MaxQuantity).WithMessage(Message);
        RuleFor(r => r.Version).GreaterThanOrEqualTo(0);
    }
}
