using PdfSharp.Fonts;

namespace Kalgee.Infrastructure.Pdf;

/// <summary>Every font name is answered with the embedded Roboto, so no PDF depends on the fonts of the server.</summary>
internal sealed class EmbeddedFontResolver : IFontResolver
{
    public const string Family = "Roboto";

    // PDFsharp has one resolver per process.
    static EmbeddedFontResolver() => GlobalFontSettings.FontResolver = new EmbeddedFontResolver();

    /// <summary>Called before the first PDF is drawn; the static constructor does the work once.</summary>
    public static void Register()
    {
    }

    public FontResolverInfo ResolveTypeface(string familyName, bool bold, bool italic) =>
        new(bold ? "Roboto-Bold" : "Roboto-Regular", false, italic);

    public byte[] GetFont(string faceName)
    {
        using var resource = typeof(EmbeddedFontResolver).Assembly.GetManifestResourceStream($"Kalgee.Infrastructure.Pdf.Fonts.{faceName}.ttf")
            ?? throw new InvalidOperationException($"The embedded font {faceName} is missing.");
        using var copy = new MemoryStream();
        resource.CopyTo(copy);
        return copy.ToArray();
    }
}
