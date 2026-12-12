using FluentValidation;

using Kalgee.Application.Files;
using Kalgee.Application.Stock;
using Kalgee.Domain.StockMasters;

namespace Kalgee.Application.StockMasters;

// Shapes of the raw material, packing and label operations in docs/api-contract.yaml (TS-018).

public static class StockMasterProblemCodes
{
    public const string CodeTaken = "code-taken";
    public const string NameTaken = "name-taken";
    public const string LabelExists = "label-exists";
}

public record RawMaterialWriteRequest
{
    public required string Code { get; init; }

    public required string Name { get; init; }

    public required Guid UnitId { get; init; }

    public Guid? CategoryId { get; init; }

    public Guid? DefaultSupplierId { get; init; }

    public decimal? StandardPrice { get; init; }

    public bool Active { get; init; } = true;
}

public sealed record RawMaterialUpdateRequest : RawMaterialWriteRequest
{
    public required long Version { get; init; }
}

public record PackingItemWriteRequest
{
    public required string Name { get; init; }

    public required PackingKind Kind { get; init; }

    public required Guid UnitId { get; init; }

    public decimal? Price { get; init; }

    public bool Active { get; init; } = true;
}

public sealed record PackingItemUpdateRequest : PackingItemWriteRequest
{
    public required long Version { get; init; }
}

public record LabelWriteRequest
{
    public required string Name { get; init; }

    public required Guid ProductId { get; init; }

    public required string Size { get; init; }

    public required string Language { get; init; }

    public required Guid UnitId { get; init; }

    public decimal? Price { get; init; }

    public Guid? DesignFileId { get; init; }

    public bool Active { get; init; } = true;
}

public sealed record LabelUpdateRequest : LabelWriteRequest
{
    public required long Version { get; init; }
}

/// <summary>Contract schema <c>RawMaterial</c>.</summary>
public sealed record RawMaterialDto(
    Guid Id, string Code, string Name, Guid UnitId, bool Active, string UnitCode, Guid StockItemId, decimal OnHandQty, bool UnitLocked, long Version)
{
    public Guid? CategoryId { get; init; }

    public Guid? DefaultSupplierId { get; init; }

    public decimal? StandardPrice { get; init; }

    public string? CategoryName { get; init; }

    public string? DefaultSupplierName { get; init; }
}

/// <summary>Contract schema <c>PackingItem</c>.</summary>
public sealed record PackingItemDto(
    Guid Id, string Name, PackingKind Kind, Guid UnitId, bool Active, string UnitCode, Guid StockItemId, decimal OnHandQty, bool UnitLocked, long Version)
{
    public decimal? Price { get; init; }
}

/// <summary>Contract schema <c>Label</c>.</summary>
public sealed record LabelDto(
    Guid Id,
    string Name,
    Guid ProductId,
    string Size,
    string Language,
    Guid UnitId,
    bool Active,
    string ProductName,
    string UnitCode,
    Guid StockItemId,
    decimal OnHandQty,
    bool UnitLocked,
    long Version)
{
    public decimal? Price { get; init; }

    public Guid? DesignFileId { get; init; }

    public FileRefDto? DesignFile { get; init; }
}

/// <summary>Contract schema <c>PriceHistoryEntry</c>.</summary>
public sealed record PriceHistoryEntryDto(Guid Id, DateTimeOffset EffectiveAt, PriceSource Source, decimal UnitPrice, decimal Quantity)
{
    public string? LotNumber { get; init; }

    public string? SupplierName { get; init; }
}

/// <summary>Contract schema <c>PriceHistory</c>: a page of entries and the summary over all of them.</summary>
public sealed record PriceHistoryDto(
    IReadOnlyList<PriceHistoryEntryDto> Items, int Page, int PageSize, long TotalCount, bool HasNextPage, decimal TotalQuantity)
{
    public decimal? LatestPrice { get; init; }

    public decimal? AveragePrice { get; init; }
}

public sealed class RawMaterialWriteRequestValidator : AbstractValidator<RawMaterialWriteRequest>
{
    public RawMaterialWriteRequestValidator()
    {
        RuleFor(r => r.Code).Must(RawMaterial.IsValidCode).WithMessage("Use 1 to 30 letters, digits, dots, dashes or underscores.");
        RuleFor(r => r.Name).NotEmpty().MaximumLength(RawMaterial.MaxNameLength);
        RuleFor(r => r.StandardPrice).Must(p => StockValidation.IsMoney(p!.Value)).WithMessage(StockValidation.MoneyMessage).When(r => r.StandardPrice is not null);
    }
}

public sealed class RawMaterialUpdateRequestValidator : AbstractValidator<RawMaterialUpdateRequest>
{
    public RawMaterialUpdateRequestValidator()
    {
        Include(new RawMaterialWriteRequestValidator());
        RuleFor(r => r.Version).GreaterThanOrEqualTo(0);
    }
}

public sealed class PackingItemWriteRequestValidator : AbstractValidator<PackingItemWriteRequest>
{
    public PackingItemWriteRequestValidator()
    {
        RuleFor(r => r.Name).NotEmpty().MaximumLength(PackingItem.MaxNameLength);
        RuleFor(r => r.Kind).IsInEnum();
        RuleFor(r => r.Price).Must(p => StockValidation.IsMoney(p!.Value)).WithMessage(StockValidation.MoneyMessage).When(r => r.Price is not null);
    }
}

public sealed class PackingItemUpdateRequestValidator : AbstractValidator<PackingItemUpdateRequest>
{
    public PackingItemUpdateRequestValidator()
    {
        Include(new PackingItemWriteRequestValidator());
        RuleFor(r => r.Version).GreaterThanOrEqualTo(0);
    }
}

public sealed class LabelWriteRequestValidator : AbstractValidator<LabelWriteRequest>
{
    public LabelWriteRequestValidator()
    {
        RuleFor(r => r.Name).NotEmpty().MaximumLength(Label.MaxNameLength);
        RuleFor(r => r.Size).NotEmpty().MaximumLength(Label.MaxSizeLength);
        RuleFor(r => r.Language).NotEmpty().MaximumLength(Label.MaxLanguageLength);
        RuleFor(r => r.Price).Must(p => StockValidation.IsMoney(p!.Value)).WithMessage(StockValidation.MoneyMessage).When(r => r.Price is not null);
    }
}

public sealed class LabelUpdateRequestValidator : AbstractValidator<LabelUpdateRequest>
{
    public LabelUpdateRequestValidator()
    {
        Include(new LabelWriteRequestValidator());
        RuleFor(r => r.Version).GreaterThanOrEqualTo(0);
    }
}
