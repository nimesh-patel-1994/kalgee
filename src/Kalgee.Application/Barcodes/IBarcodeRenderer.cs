namespace Kalgee.Application.Barcodes;

/// <summary>Draws a barcode or QR code. The symbology is a concrete one (not <see cref="Symbology.Auto"/>) that fits the value.</summary>
public interface IBarcodeRenderer
{
    /// <param name="symbology">What to draw.</param>
    /// <param name="value">The encoded text.</param>
    /// <param name="scale">The width of one module in pixels.</param>
    byte[] Png(Symbology symbology, string value, int scale);

    string Svg(Symbology symbology, string value);
}

/// <summary>One product's labels; a null line is left out.</summary>
public sealed record LabelRun(string? Name, Symbology Symbology, string Value, string? Price, int Count);

public interface ILabelSheetRenderer
{
    byte[] Render(LabelLayout layout, IReadOnlyList<LabelRun> runs);
}
