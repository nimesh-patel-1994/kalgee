using System.Text.Json.Serialization;

using FluentValidation;

namespace Kalgee.Application.Barcodes;

/// <summary>Contract schema <c>Symbology</c>.</summary>
public enum Symbology
{
    Auto,
    Code128,
    Ean13,
    Qr,
}

public enum LabelLayout
{
    /// <summary>A4, 3 x 8 labels of 70 x 37 mm.</summary>
    [JsonStringEnumMemberName("a4-24")]
    A4Sheet,

    /// <summary>One 50 x 25 mm label on a page.</summary>
    [JsonStringEnumMemberName("roll-50x25")]
    Roll,
}

public enum LabelPrice
{
    Mrp,
    Selling,
    None,
}

public sealed record BarcodeLabelItem
{
    public required Guid ProductId { get; init; }

    public required int Count { get; init; }
}

/// <summary>Contract schema <c>BarcodeLabelRequest</c>.</summary>
public sealed record BarcodeLabelRequest
{
    public required IReadOnlyList<BarcodeLabelItem> Items { get; init; }

    public LabelLayout Layout { get; init; } = LabelLayout.A4Sheet;

    public Symbology Symbology { get; init; } = Symbology.Auto;

    public LabelPrice Price { get; init; } = LabelPrice.Mrp;

    public bool ShowName { get; init; } = true;
}

public sealed class BarcodeLabelRequestValidator : AbstractValidator<BarcodeLabelRequest>
{
    public const int MaxProducts = 20;
    public const int MaxPerProduct = 500;
    public const int MaxLabels = 1000;

    public BarcodeLabelRequestValidator()
    {
        RuleFor(r => r.Items)
            .Cascade(CascadeMode.Stop)
            .NotNull()
            .NotEmpty()
            .Must(items => items.Count <= MaxProducts).WithMessage($"At most {MaxProducts} products at once.")
            .Must(items => items.Sum(i => (long)(i?.Count ?? 0)) <= MaxLabels).WithMessage($"At most {MaxLabels} labels at once.")
            .Must(items => items.Where(i => i is not null).GroupBy(i => i.ProductId).All(g => g.Sum(i => (long)i.Count) <= MaxPerProduct)).WithMessage($"At most {MaxPerProduct} labels of one product.");
        RuleForEach(r => r.Items).NotNull().ChildRules(item => item.RuleFor(i => i.Count).InclusiveBetween(1, MaxPerProduct));
        RuleFor(r => r.Layout).IsInEnum();
        RuleFor(r => r.Symbology).IsInEnum();
        RuleFor(r => r.Price).IsInEnum();
    }
}
