namespace PublisherStudio.BusinessObjects;

/// <summary>Semantic and byte-level evidence from reopening an approved, typed XLSX workbook.</summary>
/// <param name="SheetName">Verified name of the worksheet.</param>
/// <param name="RowCount">Number of requested rows preserved in the workbook.</param>
/// <param name="ColumnCount">Maximum width of the requested rows.</param>
/// <param name="PopulatedCellCount">Number of cells with an explicit value or formula.</param>
/// <param name="FormulaCount">Number of validated and calculated formulas.</param>
/// <param name="Sha256">SHA-256 of the native XLSX bytes.</param>
/// <param name="ContentSha256">SHA-256 of the signed workbook object serialized as compact JSON.</param>
/// <param name="Verifier">Version of the receiver workbook verifier.</param>
public sealed record PublisherWorkbookVerification(
    string SheetName, int RowCount, int ColumnCount, int PopulatedCellCount, int FormulaCount,
    string Sha256, string ContentSha256, string Verifier);

/// <summary>Workbook bytes and evidence verified by PublisherStudio before publication insertion.</summary>
/// <param name="Bytes">Native XLSX file.</param>
/// <param name="Verification">Verification of the exact native file against the typed request.</param>
public sealed record VerifiedPublisherWorkbook(byte[] Bytes, PublisherWorkbookVerification Verification);
