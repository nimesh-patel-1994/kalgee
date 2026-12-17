using System.Reflection;
using System.Text.Json.Serialization;

using FluentValidation;

using Kalgee.Application.Common.Errors;
using Kalgee.Domain.Approvals;
using Kalgee.Domain.Stock;

namespace Kalgee.Application.Stock;

// Shapes of the stock and approval operations in docs/api-contract.yaml (TS-017).

public static class StockProblemCodes
{
    public const string InsufficientStock = "insufficient-stock";
    public const string StockBusy = "stock-busy";

    /// <summary>422 on a sale of a pinned batch that has expired (OQ-70).</summary>
    public const string BatchExpired = "batch-expired";
    public const string OpeningStockClosed = "opening-stock-closed";
    public const string HoldingNumberTaken = "holding-number-taken";
    public const string ApprovalAlreadyDecided = "approval-already-decided";

    /// <summary>422 on approve: the request can no longer be posted as asked (supplier deactivated, number taken); it is now failed.</summary>
    public const string ApprovalFailed = "approval-failed";

    /// <summary>422 on stock-in of a finished good.</summary>
    public const string ItemTypeNotAllowed = "item-type-not-allowed";
}

/// <summary>Contract schema <c>HoldingInput</c>: one new batch (finished goods) or lot (others).</summary>
public sealed record HoldingInput
{
    public string? Number { get; init; }

    public required decimal Quantity { get; init; }

    public required decimal UnitCost { get; init; }

    public DateOnly? ManufacturedOn { get; init; }

    public DateOnly? ExpiryDate { get; init; }

    public decimal? SellingPrice { get; init; }

    public decimal? Mrp { get; init; }

    public Guid? SupplierId { get; init; }
}

/// <summary>Contract schema <c>OpeningStockRequest</c>.</summary>
public sealed record OpeningStockRequest
{
    public const int MaxLines = 50;

    public required Guid StockItemId { get; init; }

    public required IReadOnlyList<HoldingInput> Lines { get; init; }
}

/// <summary>Contract schema <c>StockAdjustmentRequest</c>.</summary>
public sealed record StockAdjustmentRequest
{
    public required Guid StockItemId { get; init; }

    public required AdjustmentDirection Direction { get; init; }

    public required decimal Quantity { get; init; }

    public required string Reason { get; init; }

    /// <summary>Add: the batch or lot that goes up. Reduce: the one holding to take from (else FEFO).</summary>
    public Guid? HoldingId { get; init; }

    /// <summary>Add only: a new batch or lot; its quantity is the adjustment's.</summary>
    public HoldingInput? NewHolding { get; init; }
}

/// <summary>Contract schema <c>ApprovalDecision</c>: the note is required (3 to 500) on reject, optional on approve.</summary>
public sealed record ApprovalDecision
{
    public string? Note { get; init; }

    public required long Version { get; init; }
}

/// <summary>Contract schema <c>StockItemSummary</c>; with <c>fields</c> the list returns only the asked properties.</summary>
public record StockItemSummaryDto(
    Guid Id,
    StockItemType ItemType,
    Guid RefId,
    string Name,
    string UnitCode,
    int UnitDecimals,
    HoldingKind HoldingKind,
    decimal OnHandQty,
    decimal MinStockQty,
    decimal ReorderQty,
    bool BelowMinimum,
    int HoldingCount,
    long Version)
{
    public string? Code { get; init; }

    public DateOnly? NearestExpiry { get; init; }
}

/// <summary>
/// Contract schema <c>StockItemDetail</c>: the summary and the holdings in FEFO order. Positional, so the generated document marks the
/// summary's properties required as the contract's <c>allOf</c> does.
/// </summary>
public sealed record StockItemDetailDto(
    Guid Id,
    StockItemType ItemType,
    Guid RefId,
    string Name,
    string UnitCode,
    int UnitDecimals,
    HoldingKind HoldingKind,
    decimal OnHandQty,
    decimal MinStockQty,
    decimal ReorderQty,
    bool BelowMinimum,
    int HoldingCount,
    long Version,
    IReadOnlyList<StockHoldingDto> Holdings)
    : StockItemSummaryDto(Id, ItemType, RefId, Name, UnitCode, UnitDecimals, HoldingKind, OnHandQty, MinStockQty, ReorderQty, BelowMinimum, HoldingCount, Version)
{
    public static StockItemDetailDto From(StockItemSummaryDto summary, IReadOnlyList<StockHoldingDto> holdings)
    {
        ArgumentNullException.ThrowIfNull(summary);
        return new StockItemDetailDto(
            summary.Id, summary.ItemType, summary.RefId, summary.Name, summary.UnitCode, summary.UnitDecimals, summary.HoldingKind, summary.OnHandQty,
            summary.MinStockQty, summary.ReorderQty, summary.BelowMinimum, summary.HoldingCount, summary.Version, holdings)
        {
            Code = summary.Code,
            NearestExpiry = summary.NearestExpiry,
        };
    }
}

/// <summary>Contract schema <c>StockHolding</c>.</summary>
public sealed record StockHoldingDto(
    Guid Id, HoldingKind Kind, string Number, decimal Quantity, decimal UnitCost, DateTimeOffset ReceivedAt, HoldingStatus Status)
{
    public decimal? SellingPrice { get; init; }

    public decimal? Mrp { get; init; }

    public DateOnly? ManufacturedOn { get; init; }

    public DateOnly? ExpiryDate { get; init; }

    /// <summary>Negative when expired (company timezone).</summary>
    public int? DaysToExpiry { get; init; }

    public Guid? SupplierId { get; init; }

    public string? SupplierName { get; init; }
}

/// <summary>Contract schema <c>StockMovement</c>.</summary>
public sealed record StockMovementDto(
    Guid Id, DateTimeOffset OccurredAt, MovementSource Source, decimal Quantity, decimal BalanceAfter, Guid HoldingId, string HoldingNumber)
{
    public decimal? UnitCost { get; init; }

    public string? Reason { get; init; }

    public string? SourceType { get; init; }

    public Guid? SourceId { get; init; }

    public string? CreatedByName { get; init; }
}

/// <summary>Contract schema <c>StockPostingResult</c>.</summary>
public sealed record StockPostingResultDto(Guid StockItemId, decimal OnHandQty, IReadOnlyList<StockMovementDto> Movements);

/// <summary>One line of the contract schema <c>AllocationPreview</c>.</summary>
public sealed record AllocationPreviewLineDto(Guid HoldingId, string Number, decimal Quantity, decimal UnitCost)
{
    public DateOnly? ExpiryDate { get; init; }
}

/// <summary>Contract schema <c>AllocationPreview</c>.</summary>
public sealed record AllocationPreviewDto(Guid StockItemId, decimal Requested, decimal Available, bool Sufficient, IReadOnlyList<AllocationPreviewLineDto> Lines)
{
    /// <summary>Σ quantity × unit cost of the lines when sufficient.</summary>
    public decimal? Value { get; init; }
}

/// <summary>Contract schema <c>StockAdjustment</c>.</summary>
public sealed record StockAdjustmentDto(
    Guid Id,
    AdjustmentKind Kind,
    Guid StockItemId,
    StockItemType ItemType,
    string ItemName,
    string UnitCode,
    AdjustmentDirection Direction,
    decimal Quantity,
    decimal Value,
    AdjustmentStatus Status,
    DateTimeOffset RequestedAt,
    long Version)
{
    public string? Reason { get; init; }

    public WastageReason? WastageReason { get; init; }

    public Guid? HoldingId { get; init; }

    public Guid? ApprovalRequestId { get; init; }

    public string? FailureReason { get; init; }

    public string? RequestedByName { get; init; }

    public DateTimeOffset? DecidedAt { get; init; }
}

/// <summary>Contract schema <c>ApprovalRequest</c>.</summary>
public sealed record ApprovalRequestDto(
    Guid Id,
    ApprovalRequestType RequestType,
    ApprovalStatus Status,
    decimal Amount,
    StockAdjustmentDto Adjustment,
    DateTimeOffset RequestedAt,
    bool ViaImpersonation,
    long Version)
{
    public string? RequestedByName { get; init; }

    public string? DecidedByName { get; init; }

    public DateTimeOffset? DecidedAt { get; init; }

    public string? Note { get; init; }
}

/// <summary>Contract schema <c>PageApprovalRequest</c>: a page and the number of pending requests (menu badge).</summary>
public sealed record ApprovalPageDto(IReadOnlyList<ApprovalRequestDto> Items, int Page, int PageSize, long TotalCount, bool HasNextPage, int PendingCount);

public sealed record StockItemQuery(string? ItemType, int? Page, int? PageSize, string? Q, string? Fields, bool? BelowMinimum, string? Sort);

public sealed record StockMovementQuery(int? Page, int? PageSize, DateTimeOffset? From, DateTimeOffset? To, string? Source);

public sealed record StockAdjustmentQuery(int? Page, int? PageSize, string? Status, string? Kind, Guid? StockItemId);

/// <summary>Contract enum values in query strings: the spelling of <see cref="JsonStringEnumMemberNameAttribute"/>.</summary>
public static class ContractEnums
{
    public static TEnum? Parse<TEnum>(string? value, string field)
        where TEnum : struct, Enum
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        foreach (var member in typeof(TEnum).GetFields(BindingFlags.Public | BindingFlags.Static))
        {
            if (string.Equals(NameOf(member), value, StringComparison.Ordinal))
            {
                return (TEnum)member.GetValue(null)!;
            }
        }

        var allowed = string.Join(", ", typeof(TEnum).GetFields(BindingFlags.Public | BindingFlags.Static).Select(NameOf));
        throw new ValidationFailedException(field, $"{field} must be one of: {allowed}.");
    }

    public static string NameOf<TEnum>(TEnum value)
        where TEnum : struct, Enum =>
        NameOf(typeof(TEnum).GetField(value.ToString())!);

    private static string NameOf(FieldInfo member) => member.GetCustomAttribute<JsonStringEnumMemberNameAttribute>()?.Name ?? member.Name;
}

public sealed class HoldingInputValidator : AbstractValidator<HoldingInput>
{
    public HoldingInputValidator()
    {
        RuleFor(h => h.Number).Must(StockRules.IsValidHoldingNumber).WithMessage("Use 1 to 30 letters, digits, dots, dashes, underscores or slashes.")
            .When(h => h.Number is not null);
        RuleFor(h => h.Quantity).Must(q => StockRules.IsValidQuantity(q, 3)).WithMessage(StockValidation.QuantityMessage);
        RuleFor(h => h.UnitCost).Must(StockRules.IsValidUnitCost).WithMessage("Enter a cost from 0 to 99,999,999.9999 with at most 4 decimals.");
        RuleFor(h => h.ExpiryDate).Must((h, expiry) => expiry >= h.ManufacturedOn).WithMessage("The expiry date cannot be before the manufacturing date.")
            .When(h => h.ExpiryDate is not null && h.ManufacturedOn is not null);
        RuleFor(h => h.SellingPrice).Must(p => StockValidation.IsMoney(p!.Value)).WithMessage(StockValidation.MoneyMessage).When(h => h.SellingPrice is not null);
        RuleFor(h => h.Mrp).Must(p => StockValidation.IsMoney(p!.Value)).WithMessage(StockValidation.MoneyMessage).When(h => h.Mrp is not null);
    }
}

public sealed class OpeningStockRequestValidator : AbstractValidator<OpeningStockRequest>
{
    public OpeningStockRequestValidator()
    {
        RuleFor(r => r.Lines).Must(l => l.Count is >= 1 and <= OpeningStockRequest.MaxLines)
            .WithMessage($"Enter 1 to {OpeningStockRequest.MaxLines} lines.");
        RuleForEach(r => r.Lines).SetValidator(new HoldingInputValidator());
    }
}

public sealed class StockAdjustmentRequestValidator : AbstractValidator<StockAdjustmentRequest>
{
    public StockAdjustmentRequestValidator()
    {
        RuleFor(r => r.Direction).IsInEnum();
        RuleFor(r => r.Quantity).Must(q => StockRules.IsValidQuantity(q, 3)).WithMessage(StockValidation.QuantityMessage);
        RuleFor(r => r.Reason).Must(r => r?.Trim().Length is >= StockAdjustment.MinReasonLength and <= StockAdjustment.MaxReasonLength)
            .WithMessage($"Give a reason of {StockAdjustment.MinReasonLength} to {StockAdjustment.MaxReasonLength} characters.");
        RuleFor(r => r.NewHolding).Must((r, h) => r.HoldingId is null != (h is null))
            .WithMessage("Add to an existing batch or lot, or enter a new one: exactly one of the two.")
            .When(r => r.Direction == AdjustmentDirection.Add);
        RuleFor(r => r.NewHolding).Null().WithMessage("A reduction takes from existing stock only.")
            .When(r => r.Direction == AdjustmentDirection.Reduce);
        RuleFor(r => r.NewHolding!).SetValidator(new HoldingInputValidator()).When(r => r.NewHolding is not null);
        RuleFor(r => r.NewHolding!.Quantity).Equal(r => r.Quantity).WithMessage("The new batch or lot has the quantity of the adjustment.")
            .When(r => r.NewHolding is not null);
    }
}

public sealed class ApprovalDecisionValidator : AbstractValidator<ApprovalDecision>
{
    public ApprovalDecisionValidator()
    {
        RuleFor(d => d.Note).MaximumLength(ApprovalRequest.MaxNoteLength);
        RuleFor(d => d.Version).GreaterThanOrEqualTo(0);
    }
}

internal static class StockValidation
{
    public const string QuantityMessage = "Enter a quantity more than 0, at most 9,999,999.999, with no more decimals than the unit allows.";

    public const string MoneyMessage = "Enter an amount from 0 to 99,999,999.99 with at most 2 decimals.";

    public static bool IsMoney(decimal value) => value is >= 0 and <= 99_999_999.99m && StockRules.HasAtMost(value, 2);
}
