using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

using ClosedXML.Excel;

using Kalgee.Application.Common.Errors;
using Kalgee.Application.Imports;
using Kalgee.Application.Masters.Imports;
using Kalgee.Domain.Importing;
using Kalgee.Infrastructure.Spreadsheets;

namespace Kalgee.UnitTests.Importing;

/// <summary>What an uploaded file may be, and what a downloaded one holds (TS-015 steps 3 and 8, SEC-BE-014, BE-T-146).</summary>
[Trait("Batch", "WB-1.3.3")]
[Trait("Scenario", "BE-T-146")]
public sealed class ImportFileTests
{
    private const string Header = "code,name,decimals,convertsTo,factor";

    private static readonly SpreadsheetReader Reader = new();
    private static readonly SpreadsheetWriter Writer = new();
    private static readonly IReadOnlyList<ImportColumn> Columns = UnitImportDefinition.ColumnList;

    [Fact]
    public void AFileOverFiveMegabytes_Is413()
    {
        var refused = Assert.Throws<PayloadTooLargeException>(() => Parse("units.csv", new byte[ImportLimits.MaxFileBytes + 1]));
        Assert.Equal(ImportLimits.MaxFileBytes, refused.MaxBytes);
    }

    [Theory]
    [InlineData("csv")]
    [InlineData("xlsx")]
    public void FiveThousandRows_AreRead_AndOneMoreIsRefused(string extension)
    {
        var format = ImportFormats.Parse(extension);
        Assert.Equal(ImportLimits.MaxRows, Parse("units." + extension, Units(format, ImportLimits.MaxRows)).Rows.Count);

        var refused = Assert.Throws<BusinessRuleException>(() => Parse("units." + extension, Units(format, ImportLimits.MaxRows + 1)));
        Assert.Equal(ImportProblemCodes.ImportTooManyRows, refused.Code);
        Assert.Equal(ImportLimits.MaxRows, refused.Extensions!["maxRows"]);
    }

    [Theory]
    [InlineData(1, 10 * 1024 * 1024)]
    [InlineData(101, 10)]
    public void AZipBombAndAnArchiveOfTooManyEntries_AreUnreadable(int entries, int bytes)
    {
        var content = Zip([("[Content_Types].xml", 10), .. Enumerable.Range(0, entries).Select(i => ($"xl/part{i}.xml", bytes))]);

        var refused = Assert.Throws<BusinessRuleException>(() => Parse("units.xlsx", content));
        Assert.Equal(ImportProblemCodes.FileUnreadable, refused.Code);
    }

    [Fact]
    public void TheTypeComesFromTheExtensionAndTheContentTogether()
    {
        byte[] binary = [0x4D, 0x5A, 0x90, 0x00, 0x03, 0x00, 0x00, 0x00, 0xFF, 0xFE];
        var workbook = Workbook(sheet => sheet.Cell(1, 1).Value = "code");

        Assert.Throws<UnsupportedFileTypeException>(() => Parse("units.xlsx", binary));
        Assert.Throws<UnsupportedFileTypeException>(() => Parse("units.csv", binary));
        Assert.Throws<UnsupportedFileTypeException>(() => Parse("units.csv", workbook));
        Assert.Throws<UnsupportedFileTypeException>(() => Parse("units.xlsx", Utf8(Header + "\nkg,Kilogram,3,,")));
        Assert.Throws<UnsupportedFileTypeException>(() => Parse("units.xls", workbook));
        Assert.Throws<UnsupportedFileTypeException>(() => Parse("units.xlsx", Zip([("readme.txt", 10)])));
    }

    [Fact]
    public void ASheetFarOverTheRowLimit_IsRefused_BeforeTheWorkbookIsOpened()
    {
        // Not a workbook the library could open: only the streamed count can say "too many rows".
        var rows = string.Concat(Enumerable.Range(2, (2 * ImportLimits.MaxRows) + 1).Select(i => $"<row r=\"{i}\"><c r=\"A{i}\"><v>{i}</v></c></row>"));
        var content = Parts(("[Content_Types].xml", "<Types/>"), ("xl/worksheets/sheet1.xml", $"<worksheet><sheetData>{rows}</sheetData></worksheet>"));

        var refused = Assert.Throws<BusinessRuleException>(() => Parse("units.xlsx", content));
        Assert.Equal(ImportProblemCodes.ImportTooManyRows, refused.Code);
    }

    [Fact]
    public void RowsAndColumnsThatOnlyHoldFormatting_DoNotCount()
    {
        var content = Workbook(sheet =>
        {
            Row(sheet, 1, "code", "name", "decimals");
            Row(sheet, 2, "kg", "Kilogram", "3");
            for (var i = 3; i <= (2 * ImportLimits.MaxRows) + 10; i++)
            {
                sheet.Cell(i, 1).Style.Font.Bold = true;
            }

            sheet.Cell(2, ImportLimits.MaxColumns + 5).Style.Font.Bold = true;
        });

        Assert.Single(Parse("units.xlsx", content).Rows);
    }

    [Theory]
    [InlineData("cells")]
    [InlineData("string")]
    public void AWorkbookTooLargeToHoldInMemory_IsUnreadable(string what)
    {
        var content = Workbook(sheet =>
        {
            Row(sheet, 1, "code", "name", "decimals");
            Row(sheet, 2, "kg", "Kilogram", "3");
            sheet.Workbook.Worksheets.Add("other").Cell(1, 1).Value = "placeholder";
        });
        content = what == "cells"
            // Formatting-only cells on a further sheet, more than the 600,000 of a workbook.
            ? Replace(content, "xl/worksheets/sheet2.xml", "<x:sheetData>", "<x:sheetData>" + EmptyCells(600_001))
            // A shared string longer than a cell may be; not repetitive, so that the ratio limit is not what refuses it.
            : Replace(content, "xl/sharedStrings.xml", "placeholder", Noise(32_768));

        var refused = Assert.Throws<BusinessRuleException>(() => Parse("units.xlsx", content));
        Assert.Equal(ImportProblemCodes.FileUnreadable, refused.Code);
    }

    [Theory]
    [InlineData("array")]
    [InlineData("dataTable")]
    [InlineData("hyperlinks")]
    [InlineData("hyperlink-reference")]
    [InlineData("table")]
    [InlineData("names")]
    [InlineData("merges")]
    [InlineData("validation-ranges")]
    [InlineData("columns")]
    [InlineData("column-reference")]
    public void ARangeTheLibraryCannotAffordToLoad_IsUnreadable(string what)
    {
        var content = Workbook(sheet =>
        {
            Row(sheet, 1, "code", "name", "decimals");
            Row(sheet, 2, "kg", "Kilogram", "3");
            var other = sheet.Workbook.Worksheets.Add("other");
            Row(other, 1, "a", "b");
            Row(other, 2, "c", "d");
            other.Range("A1:B2").CreateTable();
        });
        const string Second = "xl/worksheets/sheet2.xml";
        const string End = "</x:sheetData>";
        content = what switch
        {
            "array" or "dataTable" => Replace(content, Second, End, $"<x:row r=\"3\"><x:c r=\"A3\"><x:f t=\"{what}\" ref=\"A3:B4\">1</x:f></x:c></x:row>{End}"),
            // 5,000 cells on one sheet and 5,001 on the other.
            "hyperlinks" => Replace(
                Replace(content, "xl/worksheets/sheet1.xml", End, End + Hyperlink("A3:E1002")), Second, End, End + Hyperlink("$A$3:C1669")),
            // One validation element that names 100,001 ranges.
            "validation-ranges" => Replace(content, Second, End, End + "<x:dataValidations count=\"1\"><x:dataValidation sqref=\""
                + string.Join(' ', Enumerable.Range(3, 100_001).Select(i => $"A{i}")) + "\"/></x:dataValidations>"),
            "columns" => Replace(content, Second, "<x:sheetData>", "<x:cols>"
                + string.Concat(Enumerable.Repeat("<x:col min=\"1\" max=\"16383\" width=\"9\"/>", 31)) + "</x:cols><x:sheetData>"),
            "column-reference" => Replace(content, Second, "<x:sheetData>", "<x:cols><x:col min=\"2\" max=\"2000000000\" width=\"9\"/></x:cols><x:sheetData>"),
            "hyperlink-reference" => Replace(content, Second, End, End + Hyperlink("A:A")),
            "table" => Replace(content, PartsUnder(content, "xl/tables/").Single(), "ref=\"A1:B2\"", "ref=\"A1:B100001\""),
            "names" => Replace(content, "xl/workbook.xml", "</x:sheets>", "</x:sheets><x:definedNames>"
                + string.Concat(Enumerable.Range(1, 10_001).Select(i => $"<x:definedName name=\"n_{i}x\">other!$A${i}</x:definedName>"))
                + "</x:definedNames>"),
            _ => Replace(content, Second, End, End + "<x:mergeCells>"
                + string.Concat(Enumerable.Range(3, 100_001).Select(i => $"<x:mergeCell ref=\"A{i}:B{i}\"/>"))
                + "</x:mergeCells>"),
        };

        var refused = Assert.Throws<BusinessRuleException>(() => Parse("units.xlsx", content));
        Assert.Equal(ImportProblemCodes.FileUnreadable, refused.Code);
    }

    [Fact]
    public void ALinkInEveryRowOfAFullFile_IsRead()
    {
        var content = Workbook(sheet =>
        {
            Row(sheet, 1, "code", "name", "decimals");
            for (var row = 2; row <= ImportLimits.MaxRows + 1; row++)
            {
                Row(sheet, row, $"u{row}", $"Unit {row}", "0");
                sheet.Cell(row, 2).SetHyperlink(new XLHyperlink($"mailto:unit{row}@example.com"));
            }
        });

        Assert.Equal(ImportLimits.MaxRows, Parse("units.xlsx", content).Rows.Count);
    }

    [Fact]
    public void ColumnSettingsUpToTheLastColumn_AreRead()
    {
        var content = Workbook(sheet =>
        {
            Row(sheet, 1, "code", "name", "decimals");
            Row(sheet, 2, "kg", "Kilogram", "3");
        });
        content = Replace(content, "xl/worksheets/sheet1.xml", "<x:sheetData>", "<x:cols><x:col min=\"4\" max=\"16384\" width=\"9\"/></x:cols><x:sheetData>");

        Assert.Single(Parse("units.xlsx", content).Rows);
    }

    [Fact]
    public void HyperlinksOfAThousandCells_AreRead()
    {
        var content = Workbook(sheet =>
        {
            Row(sheet, 1, "code", "name", "decimals");
            Row(sheet, 2, "kg", "Kilogram", "3");
        });
        content = Replace(content, "xl/worksheets/sheet1.xml", "</x:sheetData>", "</x:sheetData>" + Hyperlink("A3:J102"));

        Assert.Single(Parse("units.xlsx", content).Rows);
    }

    [Theory]
    [InlineData("csv")]
    [InlineData("xlsx")]
    public void AHundredAndOneColumns_AreUnreadable(string extension)
    {
        string[] header = [.. Enumerable.Range(1, ImportLimits.MaxColumns + 1).Select(i => $"c{i}")];
        var content = Writer.Write(ImportFormats.Parse(extension), "units", header, [header]);

        var refused = Assert.Throws<BusinessRuleException>(() => Parse("units." + extension, content));
        Assert.Equal(ImportProblemCodes.FileUnreadable, refused.Code);
    }

    [Fact]
    public void CommasInsideAQuotedCsvField_AreNotColumns()
    {
        var commas = new string(',', 500);

        var row = Assert.Single(Parse("units.csv", Utf8($"code,name,decimals\r\nkg,\"{commas}\"\"x\",3")).Rows);

        Assert.Equal(commas + "\"x", row.Values["name"]);
    }

    [Fact]
    public void ADamagedWorkbook_IsUnreadable()
    {
        var refused = Assert.Throws<BusinessRuleException>(() => Parse("units.xlsx", Zip([("[Content_Types].xml", 10)])));
        Assert.Equal(ImportProblemCodes.FileUnreadable, refused.Code);
    }

    [Fact]
    public void AMissingAndAnUnknownColumn_AreATemplateMismatch()
    {
        var refused = Assert.Throws<BusinessRuleException>(() => Parse("units.csv", Utf8("code,name,colour\nkg,Kilogram,red")));

        Assert.Equal(ImportProblemCodes.TemplateMismatch, refused.Code);
        Assert.Equal(["decimals"], Assert.IsType<string[]>(refused.Extensions!["missingColumns"]));
        Assert.Equal(["colour"], Assert.IsType<string[]>(refused.Extensions!["unknownColumns"]));
    }

    [Theory]
    [InlineData("")]
    [InlineData(Header)]
    [InlineData(Header + "\r\n,,,,\r\n\r\n")]
    public void AFileWithoutDataRows_IsEmpty(string text)
    {
        var refused = Assert.Throws<BusinessRuleException>(() => Parse("units.csv", Utf8(text)));
        Assert.Equal(ImportProblemCodes.ImportEmpty, refused.Code);
    }

    [Fact]
    public void ACsvWithAByteOrderMark_IsRead_WithHeadersInAnyOrderAndCase()
    {
        var content = new UTF8Encoding(true).GetPreamble().Concat(Utf8("NAME,Code,decimals\r\n\r\n\"Kilogram, net\",kg,3\r\n")).ToArray();

        var file = Parse("UNITS.CSV", content);

        Assert.Equal(ImportFormat.Csv, file.Format);
        var row = Assert.Single(file.Rows);
        Assert.Equal(3, row.Number);
        Assert.Equal("kg", row.Values["code"]);
        Assert.Equal("Kilogram, net", row.Values["name"]);
        Assert.False(row.Values.ContainsKey("factor"));
        Assert.Empty(row.Errors);
    }

    [Fact]
    public void AFormulaCell_IsARowError_AndIsNotEvaluated()
    {
        var content = Workbook(sheet =>
        {
            Row(sheet, 1, "code", "name", "decimals");
            Row(sheet, 2, "kg", string.Empty, "3");
            sheet.Cell(2, 2).FormulaA1 = "1+1";
        });

        var row = Assert.Single(Parse("units.xlsx", content).Rows);

        var error = Assert.Single(row.Errors);
        Assert.Equal((ImportProblemCodes.FormulaNotAllowed, "name"), (error.Code, error.Column));
        Assert.Equal("=1+1", row.Values["name"]);
    }

    [Fact]
    public void ACellOfAThousandAndOneCharacters_IsARowError()
    {
        var content = Utf8($"code,name,decimals\nkg,{new string('a', ImportLimits.MaxCellLength)},3\ng,{new string('a', ImportLimits.MaxCellLength + 1)},0");

        var rows = Parse("units.csv", content).Rows;

        Assert.Empty(rows[0].Errors);
        var error = Assert.Single(rows[1].Errors);
        Assert.Equal((ImportProblemCodes.ValueTooLong, "name"), (error.Code, error.Column));
        Assert.Equal(ImportLimits.MaxCellLength, rows[1].Values["name"]!.Length);
    }

    [Theory]
    [InlineData(ImportFormat.Csv)]
    [InlineData(ImportFormat.Xlsx)]
    public void AValueThatLooksLikeAFormula_IsWrittenAsText_AndReadsBackAsItWas(ImportFormat format)
    {
        string[] values = ["=1+1", "+91", "-5", "@name", "'quoted"];
        var content = Writer.Write(format, "units", ["code", "name", "decimals", "convertsTo", "factor"], [values]);

        var sheet = Reader.Read("units." + ImportFormats.Extension(format), content, 10);

        var cells = Assert.Single(sheet.Rows).Cells;
        Assert.All(cells, c => Assert.False(c.IsFormula));
        Assert.Equal(["'=1+1", "'+91", "'-5", "'@name", "'quoted"], cells.Select(c => c.Text));
        Assert.Equal(values, Parse("units." + ImportFormats.Extension(format), content).Rows[0].Values.Values);
    }

    [Theory]
    [InlineData(ImportFormat.Csv)]
    [InlineData(ImportFormat.Xlsx)]
    public void ATemplate_HasTheColumnsAndNoRows(ImportFormat format)
    {
        var content = Writer.WriteTemplate(format, "units", Columns, [["kg", "Kilogram", "3", "", ""]]);

        var sheet = Reader.Read("units." + ImportFormats.Extension(format), content, 10);

        Assert.Equal(Columns.Select(c => c.Key), sheet.Header);
        Assert.Empty(sheet.Rows);
        if (format == ImportFormat.Xlsx)
        {
            using var workbook = new XLWorkbook(new MemoryStream(content));
            Assert.Equal(["units", "Example", "Instructions"], workbook.Worksheets.Select(w => w.Name));
        }
    }

    private static byte[] Parts(params (string Name, string Text)[] parts)
    {
        using var buffer = new MemoryStream();
        using (var archive = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, text) in parts)
            {
                using var stream = archive.CreateEntry(name).Open();
                stream.Write(Utf8(text));
            }
        }

        return buffer.ToArray();
    }

    /// <summary>The workbook with a text of one of its parts replaced.</summary>
    private static byte[] Replace(byte[] workbook, string part, string old, string replacement)
    {
        using var buffer = new MemoryStream();
        buffer.Write(workbook);
        using (var archive = new ZipArchive(buffer, ZipArchiveMode.Update, leaveOpen: true))
        {
            var entry = archive.GetEntry(part)!;
            string text;
            using (var reader = new StreamReader(entry.Open()))
            {
                text = reader.ReadToEnd();
            }

            Assert.Contains(old, text, StringComparison.Ordinal);
            entry.Delete();
            using var writer = new StreamWriter(archive.CreateEntry(part).Open());
            writer.Write(text.Replace(old, replacement, StringComparison.Ordinal));
        }

        return buffer.ToArray();
    }

    private static string Hyperlink(string range) => $"<x:hyperlinks><x:hyperlink ref=\"{range}\" location=\"A1\" display=\"x\"/></x:hyperlinks>";

    private static IEnumerable<string> PartsUnder(byte[] workbook, string folder)
    {
        using var archive = new ZipArchive(new MemoryStream(workbook));
        return [.. archive.Entries.Select(e => e.FullName).Where(n => n.StartsWith(folder, StringComparison.Ordinal))];
    }

    /// <summary>Rows of 100 cells without a value; the references differ, so they stay within the ratio limit.</summary>
    private static string EmptyCells(int count) => string.Concat(Enumerable.Range(0, count)
        .Chunk(100)
        .Select((cells, i) => $"<x:row r=\"{i + 10}\">{string.Concat(cells.Select(c => $"<x:c r=\"{(char)('A' + (c % 100 / 26))}{(char)('A' + (c % 26))}{i + 10}\"/>"))}</x:row>"));

    private static string Noise(int length) => Convert.ToHexString(RandomNumberGenerator.GetBytes((length + 1) / 2))[..length];

    private static ParsedFile Parse(string fileName, byte[] content) => ImportFileParser.Parse(Reader, fileName, content, Columns);

    private static byte[] Utf8(string text) => Encoding.UTF8.GetBytes(text);

    private static byte[] Units(ImportFormat format, int count) => Writer.Write(
        format, "units", ["code", "name", "decimals"], [.. Enumerable.Range(1, count).Select(i => (IReadOnlyList<string?>)[$"u{i}", $"Unit {i}", "0"])]);

    private static void Row(IXLWorksheet sheet, int number, params string[] values)
    {
        for (var i = 0; i < values.Length; i++)
        {
            sheet.Cell(number, i + 1).Value = values[i];
        }
    }

    private static byte[] Workbook(Action<IXLWorksheet> fill)
    {
        using var workbook = new XLWorkbook();
        fill(workbook.Worksheets.Add("units"));
        using var buffer = new MemoryStream();
        workbook.SaveAs(buffer);
        return buffer.ToArray();
    }

    /// <summary>An archive of entries of zeros, which compress far better than 100:1 when large.</summary>
    private static byte[] Zip(IEnumerable<(string Name, int Bytes)> entries)
    {
        using var buffer = new MemoryStream();
        using (var archive = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, bytes) in entries)
            {
                using var stream = archive.CreateEntry(name, CompressionLevel.SmallestSize).Open();
                stream.Write(new byte[bytes]);
            }
        }

        return buffer.ToArray();
    }
}
