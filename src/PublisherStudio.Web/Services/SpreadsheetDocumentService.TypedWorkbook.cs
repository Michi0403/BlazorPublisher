using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Xml;
using System.Xml.Linq;
using PublisherStudio.BusinessObjects;

namespace PublisherStudio.Services;

public sealed partial class SpreadsheetDocumentService
{
    private const int MaximumTypedRows = 256;
    private const int MaximumTypedColumns = 64;
    private const int MaximumTypedCells = 8192;
    private const int MaximumCellTextLength = 32767;
    private const string TypedWorkbookVerifier = "publisherstudio.xlsx-typed-v1";
    private const string FirstWorksheetPart = "xl/worksheets/sheet1.xml";

    private readonly ILogger<SpreadsheetDocumentService> _typedWorkbookLogger;

    private sealed record TypedCell(string Type, string Value, string? Formula = null);

    /// <summary>Creates a native worksheet from typed rows and independently reopens it before returning evidence.</summary>
    /// <param name="workbook">Approved workbook object containing one sheet name and bounded rows.</param>
    /// <returns>The verified native workbook and its receipt.</returns>
    public VerifiedPublisherWorkbook CreateVerifiedWorkbook(JsonElement workbook)
    {
        try
        {
            if (workbook.ValueKind != JsonValueKind.Object || workbook.EnumerateObject().Count() != 2 ||
                !workbook.TryGetProperty("sheetName", out var sheet) || sheet.ValueKind != JsonValueKind.String ||
                !workbook.TryGetProperty("rows", out var rows) || rows.ValueKind != JsonValueKind.Array)
                throw new InvalidDataException("A typed workbook must contain a sheetName string and a rows array.");
            var sheetName = sheet.GetString()!;
            if (!string.Equals(sheetName, NormalizeSheetName(sheetName), StringComparison.Ordinal))
                throw new InvalidDataException("The workbook sheet name must be a valid Excel worksheet name of 1 to 31 characters.");
            VerifyWorkbookText(sheetName);

            var rowCount = rows.GetArrayLength();
            if (rowCount is < 1 or > MaximumTypedRows)
                throw new InvalidDataException($"A typed workbook must contain between 1 and {MaximumTypedRows} rows.");

            var cells = new Dictionary<(int Row, int Column), TypedCell>();
            var formulas = new Dictionary<(int Row, int Column), string>();
            var columnCount = 0;
            var cellCount = 0;
            var rowNumber = 0;
            foreach (var row in rows.EnumerateArray())
            {
                rowNumber++;
                if (row.ValueKind != JsonValueKind.Array || row.GetArrayLength() is < 1 or > MaximumTypedColumns)
                    throw new InvalidDataException($"Workbook rows must contain between 1 and {MaximumTypedColumns} cells.");
                columnCount = Math.Max(columnCount, row.GetArrayLength());
                var column = 0;
                foreach (var value in row.EnumerateArray())
                {
                    if (++cellCount > MaximumTypedCells)
                        throw new InvalidDataException($"A typed workbook cannot exceed {MaximumTypedCells} cells.");
                    var coordinate = (rowNumber, ++column);
                    if (value.ValueKind == JsonValueKind.Null) continue;
                    if (value.ValueKind == JsonValueKind.Object)
                    {
                        if (value.EnumerateObject().Count() != 1 ||
                            !value.TryGetProperty("sum", out var sum) || sum.ValueKind != JsonValueKind.String)
                            throw new InvalidDataException("The only supported workbook formula object is a same-sheet sum range.");
                        formulas.Add(coordinate, sum.GetString()!);
                    }
                    else
                    {
                        cells.Add(coordinate, ReadLiteral(value));
                    }
                }
            }
            if (!cells.Values.Any(cell => cell.Type != "inlineStr" || !string.IsNullOrWhiteSpace(cell.Value)))
                throw new InvalidDataException("A typed workbook must contain at least one usable value.");

            // Resolve every formula against the same immutable set of literal cells. This rejects dependent formulas and cycles.
            var calculated = formulas.Select(item => KeyValuePair.Create(item.Key, CalculateSum(item.Value, cells))).ToArray();
            foreach (var (coordinate, cell) in calculated)
                cells.Add(coordinate, cell);

            var bytes = WriteTypedWorkbook(sheetName, rowCount, columnCount, cells);
            VerifyTypedWorkbook(bytes, sheetName, rowCount, columnCount, cells);
            _typedWorkbookLogger.LogDebug(
                "Verified workbook with {RowCount} rows, {ColumnCount} columns, {CellCount} populated cells and {FormulaCount} formulas.",
                rowCount, columnCount, cells.Count, formulas.Count);
            return new VerifiedPublisherWorkbook(bytes, new PublisherWorkbookVerification(
                sheetName, rowCount, columnCount, cells.Count, formulas.Count,
                Convert.ToHexString(SHA256.HashData(bytes)),
                Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(workbook))),
                TypedWorkbookVerifier));
        }
        catch (Exception exception)
        {
            _typedWorkbookLogger.LogWarning("Typed workbook creation could not be verified ({ErrorType}).", exception.GetType().Name);
            throw;
        }

        TypedCell ReadLiteral(JsonElement value) => value.ValueKind switch
        {
            JsonValueKind.String => new TypedCell("inlineStr", VerifyWorkbookText(value.GetString()!)),
            JsonValueKind.Number when value.TryGetDecimal(out var number) => new TypedCell("n", ExcelNumber(number)),
            JsonValueKind.True => new TypedCell("b", "1"),
            JsonValueKind.False => new TypedCell("b", "0"),
            _ => throw new InvalidDataException("Workbook cells must be text, Excel numbers, booleans, null, or a supported formula.")
        };

        string VerifyWorkbookText(string text)
        {
            if (text.Length > MaximumCellTextLength)
                throw new InvalidDataException($"Workbook cell text cannot exceed {MaximumCellTextLength} characters.");
            return XmlConvert.VerifyXmlChars(text);
        }

        string ExcelNumber(decimal value)
        {
            var serialized = ((double)value).ToString("G15", CultureInfo.InvariantCulture);
            if (!decimal.TryParse(serialized, NumberStyles.Float, CultureInfo.InvariantCulture, out var roundTrip) || roundTrip != value)
                throw new InvalidDataException("The workbook number exceeds Excel's 15-digit precision. Use text when exact digits are required.");
            return serialized;
        }

        TypedCell CalculateSum(string range, IReadOnlyDictionary<(int Row, int Column), TypedCell> literals)
        {
            var separator = range.IndexOf(':');
            if (range.Length > 13 || separator < 0)
                throw new InvalidDataException("A workbook sum must use an uppercase cell range such as B2:B4 on the same sheet.");
            var (firstRow, firstColumn) = ReadTypedCellReference(range[..separator]);
            var (lastRow, lastColumn) = ReadTypedCellReference(range[(separator + 1)..]);
            if (firstRow > lastRow || firstColumn > lastColumn || lastRow > MaximumTypedRows || lastColumn > MaximumTypedColumns ||
                (lastRow - firstRow + 1) * (lastColumn - firstColumn + 1) > MaximumTypedCells)
                throw new InvalidDataException("The workbook sum range is reversed or exceeds the supported worksheet bounds.");
            var total = 0m;
            try
            {
                for (var row = firstRow; row <= lastRow; row++)
                for (var column = firstColumn; column <= lastColumn; column++)
                {
                    if (!literals.TryGetValue((row, column), out var cell) || cell.Type != "n")
                        throw new InvalidDataException("A workbook sum may reference only explicit numeric literals.");
                    total += decimal.Parse(cell.Value, NumberStyles.Float, CultureInfo.InvariantCulture);
                }
            }
            catch (OverflowException)
            {
                throw new InvalidDataException("The workbook sum exceeds the supported numeric range.");
            }
            return new TypedCell("n", ExcelNumber(total), $"SUM({range})");
        }

        byte[] WriteTypedWorkbook(string sheetName, int rowCount, int columnCount,
            IReadOnlyDictionary<(int Row, int Column), TypedCell> cells)
        {
            using var stream = new MemoryStream();
            stream.Write(CreateBlankXlsx(sheetName));
            stream.Position = 0;
            using (var archive = new ZipArchive(stream, ZipArchiveMode.Update, leaveOpen: true))
            {
                var sheet = LoadEntry(archive, FirstWorksheetPart);
                var root = sheet.Root!;
                var data = root.Element(Main + "sheetData")!;
                root.Element(Main + "dimension")!.SetAttributeValue("ref", $"A1:{CellAddress(rowCount, columnCount)}");
                for (var rowNumber = 1; rowNumber <= rowCount; rowNumber++)
                {
                    var row = new XElement(Main + "row", new XAttribute("r", rowNumber));
                    for (var column = 1; column <= columnCount; column++)
                    {
                        if (!cells.TryGetValue((rowNumber, column), out var value)) continue;
                        var cell = new XElement(
                            Main + "c",
                            new XAttribute("r", CellAddress(rowNumber, column)),
                            new XAttribute("t", value.Type));
                        if (value.Formula is not null) cell.Add(new XElement(Main + "f", value.Formula));
                        cell.Add(value.Type == "inlineStr"
                            ? new XElement(Main + "is", new XElement(Main + "t",
                                new XAttribute(XNamespace.Xml + "space", "preserve"), value.Value))
                            : new XElement(Main + "v", value.Value));
                        row.Add(cell);
                    }
                    data.Add(row);
                }
                archive.GetEntry(FirstWorksheetPart)!.Delete();
                // The XLSX reader must see carriage returns literally even though XML normalizes physical line endings.
                var replacement = archive.CreateEntry(FirstWorksheetPart, CompressionLevel.Optimal);
                using var output = replacement.Open();
                using var writer = XmlWriter.Create(output, new XmlWriterSettings { NewLineHandling = NewLineHandling.Entitize });
                sheet.Save(writer);
            }
            return stream.ToArray();
        }

        void VerifyTypedWorkbook(byte[] bytes, string sheetName, int rowCount, int columnCount,
            IReadOnlyDictionary<(int Row, int Column), TypedCell> expectedCells)
        {
            using var archive = new ZipArchive(new MemoryStream(bytes, writable: false));
            var sheets = LoadEntry(archive, "xl/workbook.xml").Root!.Element(Main + "sheets")!.Elements(Main + "sheet");
            var sheet = sheets.Single();
            var relations = LoadEntry(archive, "xl/_rels/workbook.xml.rels").Root!;
            var target = relations.Elements(PackageRelationships + "Relationship")
                .Single(child => (string?)child.Attribute("Id") == (string?)sheet.Attribute(Relationships + "id"));
            var worksheet = LoadEntry(archive, NormalizeArchivePath("xl", (string?)target.Attribute("Target") ?? "")).Root!;
            var rows = worksheet.Element(Main + "sheetData")!.Elements(Main + "row").ToArray();
            if ((string?)sheet.Attribute("name") != sheetName || rows.Length != rowCount ||
                (string?)worksheet.Element(Main + "dimension")?.Attribute("ref") != $"A1:{CellAddress(rowCount, columnCount)}")
                throw new InvalidDataException("The reopened workbook did not preserve the requested worksheet and bounds.");

            var actual = rows.SelectMany(row => row.Elements(Main + "c"))
                .ToDictionary(cell => (string)cell.Attribute("r")!, cell => new TypedCell(
                    (string?)cell.Attribute("t") ?? "n",
                    cell.Element(Main + "is")?.Element(Main + "t")?.Value ?? cell.Element(Main + "v")?.Value ?? "",
                    cell.Element(Main + "f")?.Value), StringComparer.Ordinal);
            if (actual.Count != expectedCells.Count || expectedCells.Any(item =>
                !actual.TryGetValue(CellAddress(item.Key.Row, item.Key.Column), out var read) || read != item.Value))
                throw new InvalidDataException("The reopened workbook did not preserve the approved cells, types, formulas, or calculated values.");
        }

        (int Row, int Column) ReadTypedCellReference(string address)
        {
            if (address.Length is < 2 or > 6)
                throw new InvalidDataException("A workbook sum must use an uppercase cell range such as B2:B4 on the same sheet.");
            var cell = ParseCellReference(address, 0);
            if (cell.Row > MaximumTypedRows || cell.Column > MaximumTypedColumns ||
                !string.Equals(address, CellAddress(cell.Row, cell.Column), StringComparison.Ordinal))
                throw new InvalidDataException("A workbook sum must use an uppercase cell range such as B2:B4 within the same sheet.");
            return cell;
        }

        string CellAddress(int row, int column) => ColumnName(column) + row.ToString(CultureInfo.InvariantCulture);
    }
}
