namespace Kalgee.Application.Common;

/// <summary>Text that a spreadsheet does not run as a formula (SEC-BE-014, SEC-BE-015): offboarding export and master exports.</summary>
public static class SafeCsv
{
    private const string FormulaStarts = "=+-@\t\r\n";

    /// <summary>The value, prefixed with <c>'</c> when a spreadsheet would read its start as a formula.</summary>
    public static string Protect(string? value) =>
        string.IsNullOrEmpty(value) ? string.Empty
        : FormulaStarts.Contains(value[0], StringComparison.Ordinal) ? "'" + value
        : value;

    /// <summary>A quoted CSV cell; null is an empty cell.</summary>
    public static string Cell(string? value) =>
        string.IsNullOrEmpty(value) ? string.Empty : "\"" + Protect(value).Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";

    /// <summary>One CRLF-ended line for each row.</summary>
    public static void Write(TextWriter writer, IEnumerable<IReadOnlyList<string?>> rows)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(rows);
        foreach (var row in rows)
        {
            writer.Write(string.Join(',', row.Select(Cell)));
            writer.Write("\r\n");
        }
    }
}
