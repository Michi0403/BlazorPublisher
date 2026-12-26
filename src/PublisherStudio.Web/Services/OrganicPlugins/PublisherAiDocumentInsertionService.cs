using PublisherStudio.Services.Publication;
using SkiaSharp;
using SkiaSharp.HarfBuzz;
using System.Net;
using System.Text;
using PublisherStudio.BusinessObjects;

namespace PublisherStudio.Services.OrganicPlugins;

/// <summary>
/// Applies results of an explicit, locally initiated AI Assist operation to the
/// original document through the normal undoable EditorStateService operations.
/// Unsolicited 1-Wire proposals never receive an insertion intent.
/// </summary>
/// <param name="editor">Original scoped publication state and undo operations.</param>
/// <param name="richText">Native OpenXML story creator.</param>
/// <param name="spreadsheets">Native spreadsheet parser and validator.</param>
/// <param name="files">Native publication serializer for a durable typed workbook effect.</param>
/// <param name="recovery">Normal publication recovery store.</param>
/// <param name="documentCreations">Protected workbook operation ownership and prepared result identity.</param>
/// <param name="organicOptions">Configured 1-Wire transport limits.</param>
/// <param name="layout">Finds a free position on the approved page.</param>
/// <param name="logger">Structured diagnostics for insertion and skipped proposals.</param>
public sealed class PublisherAiDocumentInsertionService(
    EditorStateService editor,
    RichTextDocumentFactory richText,
    SpreadsheetDocumentService spreadsheets,
    PublicationFileService files,
    PublicationRecoveryService recovery,
    OrganicDocumentCreationStore documentCreations,
    Microsoft.Extensions.Options.IOptions<OrganicPluginOptions> organicOptions,
    IPublicationElementLayoutService layout,
    ILogger<PublisherAiDocumentInsertionService> logger)
{
    private byte[] ExportApprovedStoryPdf(string text)
    {
        try
        {
            // The input is approved plain text, never arbitrary DOCX or markup. Keep the editable
            // OpenXML Story separate from this server-side print rendition.
            using var stream = new MemoryStream();
            using var paint = new SKPaint { Color = SKColors.Black, IsAntialias = true };
            using var face = SKTypeface.FromFamilyName("Arial") ?? SKTypeface.Default;
            using var font = new SKFont(face, 12);
            using (var pdf = SKDocument.CreatePdf(stream) ?? throw new InvalidDataException("PDF renderer unavailable."))
            {
                const int width = 595, height = 842, margin = 52, spacing = 18;
                var canvas = pdf.BeginPage(width, height);
                var y = margin + spacing;
                foreach (var line in text.ReplaceLineEndings("\n").Replace("\t", "    ").Split('\n'))
                {
                    var offset = 0;
                    do
                    {
                        if (y > height - margin)
                        {
                            pdf.EndPage();
                            canvas = pdf.BeginPage(width, height);
                            y = margin + spacing;
                        }
                        if (offset < line.Length)
                        {
                            var part = line.Substring(offset, Math.Min(512, line.Length - offset));
                            var count = font.BreakText(part, width - margin * 2, paint);
                            if (count < part.Length && count > 0 && part.LastIndexOf(' ', count - 1) is > 0 and var split)
                                count = split + 1;
                            if (count > 0 && char.IsHighSurrogate(part[count - 1])) count--;
                            if (count <= 0 || !font.ContainsGlyphs(part[..count]))
                                throw new InvalidDataException("The server font cannot print this text. Choose DOCX to preserve it.");
                            canvas.DrawShapedText(part[..count], margin, y, SKTextAlign.Left, font, paint);
                            offset += count;
                        }
                        y += spacing;
                    } while (offset < line.Length);
                }
                pdf.EndPage();
                pdf.Close();
            }
            var file = stream.ToArray();
            if (!file.AsSpan().StartsWith("%PDF-"u8) || file.AsSpan().LastIndexOf("%%EOF"u8) < 0)
                throw new InvalidDataException("Incomplete Story PDF.");
            return file;
        }
        catch (Exception exception)
        {
            logger.LogError("Unable to render a Story before publication insertion ({Failure}).", exception.GetType().Name);
            throw;
        }
    }

    private sealed record PendingInsertion(Guid DocumentId, Guid PageId, Guid? ElementId, string Kind);
    private readonly Dictionary<string, PendingInsertion> pending = new(StringComparer.Ordinal);

    /// <summary>Records the actual local document and selection before the user sends a Council request.</summary>
    /// <param name="target">Opaque result correlation token from the initiating user action.</param>
    /// <param name="kind">The native document format selected by the user.</param>
    public void Authorize(string target, string kind)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(target)) throw new ArgumentException("An insertion target is required.", nameof(target));
            pending[target] = new PendingInsertion(editor.Document.Id, editor.CurrentPage.Id,
                editor.SelectedElement?.Id, kind);
            logger.LogInformation("Authorized locally initiated AI Assist result for {Kind}.", kind);
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Could not authorize AI Assist insertion intent.");
            throw;
        }
    }

    /// <summary>Withdraws an intent when the associated request could not be sent.</summary>
    /// <param name="target">Opaque correlation token to invalidate.</param>
    public void Cancel(string target)
    {
        try { pending.Remove(target); }
        catch (Exception exception)
        {
            logger.LogError(exception, "Could not cancel AI Assist insertion intent.");
            throw;
        }
    }

    /// <summary>
    /// Applies only a correlated local intent. Keeps proposals reviewable when the
    /// active document/page changed or the intended element is missing/locked.
    /// </summary>
    /// <param name="proposal">A text proposal received through the approved 1-Wire function.</param>
    /// <returns>True only when the exact matching user-authorized result was committed.</returns>
    public bool TryApply(OrganicTextInsertionProposal proposal)
    {
        try
        {
            if (!pending.TryGetValue(proposal.Target, out var intent)) return false;
            if (editor.Document.Id != intent.DocumentId || editor.CurrentPage.Id != intent.PageId)
            {
                logger.LogWarning("AI Assist result {ProposalId} was not inserted: document or page changed.", proposal.Id);
                return false;
            }
            if (string.IsNullOrWhiteSpace(proposal.Text)) return false;
            if (intent.Kind is not ("writing" or "spreadsheet")) return false;
            if (intent.ElementId is { } elementId)
            {
                var original = editor.CurrentPage.Elements.FirstOrDefault(item => item.Id == elementId);
                if (original is null || original.Locked)
                {
                    logger.LogWarning("AI Assist result {ProposalId} was not inserted: target unavailable.", proposal.Id);
                    return false;
                }
                editor.SetPrimarySelection(elementId);
            }
            if (string.Equals(intent.Kind, "spreadsheet", StringComparison.OrdinalIgnoreCase))
            {
                var csv = NormalizeCsv(proposal.Text);
                var bytes = Encoding.UTF8.GetBytes(csv);
                spreadsheets.ValidateWorkbookContent(bytes, SpreadsheetStorageFormat.Csv);
                var preview = spreadsheets.RenderPreviewHtml(bytes, SpreadsheetStorageFormat.Csv, out var sheetName);
                if (intent.ElementId.HasValue && editor.SelectedElement is SpreadsheetElement)
                    editor.UpdateSpreadsheetDocument(bytes, "AI spreadsheet.csv", SpreadsheetStorageFormat.Csv, preview, sheetName);
                else
                    editor.AddSpreadsheet(bytes, "AI spreadsheet.csv", SpreadsheetStorageFormat.Csv);
            }
            else if (string.Equals(intent.Kind, "writing", StringComparison.OrdinalIgnoreCase))
            {
                var text = proposal.Text;
                // Create/validate the document bytes before mutating the publication.
                var content = richText.CreateOpenXmlFromPlainText(text);
                var preview = "<p>" + WebUtility.HtmlEncode(text).Replace("\r\n", "\n", StringComparison.Ordinal).Replace("\n", "<br/>", StringComparison.Ordinal) + "</p>";
                var background = editor.SelectedElement is TextFrameElement existing ? existing.DocumentBackground : "transparent";
                if (intent.ElementId is null || editor.SelectedElement is not TextFrameElement)
                    editor.AddText();
                editor.UpdateTextDocument(content, preview, background);
            }
            else return false;
            pending.Remove(proposal.Target);
            logger.LogInformation("AI Assist proposal {ProposalId} inserted into publication through editor history.", proposal.Id);
            return true;
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "AI Assist proposal {ProposalId} could not be inserted.", proposal.Id);
            // The proposal and intent remain available for review/retry; never mark an unsuccessful insert complete.
            return false;
        }
    }

    /// <summary>
    /// Builds a snapshot of this editor session (publication, pages and the spreadsheet/text objects) for the 1-Wire session list.
    /// Must be called on the owning circuit's synchronization context.
    /// </summary>
    /// <param name="sessionId">Identifier under which the session is registered.</param>
    /// <returns>The current session snapshot.</returns>
    public PublisherEditorSessionSnapshot DescribeSession(Guid sessionId)
    {
        try
        {
            var document = editor.Document;
            var snapshot = new PublisherEditorSessionSnapshot
            {
                Id = sessionId,
                PublicationId = document.Id,
                CurrentPageId = editor.SelectedPageId,
                Title = document.Name,
                PageCount = document.Pages.Count,
                CurrentPage = document.Pages.FindIndex(page => page.Id == editor.SelectedPageId) + 1
            };
            for (var pageIndex = 0; pageIndex < document.Pages.Count; pageIndex++)
            {
                foreach (var element in document.Pages[pageIndex].Elements)
                {
                    var kind = element is SpreadsheetElement ? "spreadsheet" : element is TextFrameElement ? "text" : string.Empty;
                    if (kind.Length == 0) continue;
                    snapshot.Objects.Add(new PublisherEditorObjectSnapshot { Id = element.Id, PageId = document.Pages[pageIndex].Id, Kind = kind, Title = element.Name, Page = pageIndex + 1 });
                }
            }
            return snapshot;
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Could not describe the editor session for the 1-Wire session list.");
            throw;
        }
    }

    /// <summary>
    /// Creates one new native spreadsheet or text object from an already approved 1-Wire request, using the same
    /// validators and undoable editor operations as the user-initiated AI Assist path. Must be called on the owning circuit's
    /// synchronization context. "visible" selects the new object (and its page) for the user; "silent" restores the previous page and selection.
    /// </summary>
    /// <param name="request">The approved creation request.</param>
    /// <param name="exportStoryAsync">Exports a story through the owning circuit’s embedded editor.</param>
    /// <returns>A result describing the created object, or the reason nothing was created.</returns>
    public async Task<PublisherDocumentCreateResult> CreateDocumentAsync(
        PublisherDocumentCreateRequest request, Func<byte[], string, Task<byte[]>> exportStoryAsync)
    {
        try
        {
            var kind = (request.Kind ?? string.Empty).Trim().ToLowerInvariant();
            var presentation = string.Equals((request.Presentation ?? string.Empty).Trim(), "silent", StringComparison.OrdinalIgnoreCase) ? "silent" : "visible";
            if ((request.Transcript is not null || request.ExpectedPublicationId.HasValue) && request.ExpectedPublicationId != editor.Document.Id)
                return CreateFailure("The requested publication is no longer open in the selected editor session.");
            var pages = editor.Document.Pages;
            var targetIndex = request.TargetPage is { } requested ? requested - 1 : pages.FindIndex(page => page.Id == editor.SelectedPageId);
            if (kind is not ("spreadsheet" or "text" or "pdf" or "rtf" or "html" or "txt" or "csv"))
                return CreateFailure("kind must be 'spreadsheet', 'text' (Word), 'pdf', 'rtf', 'html', 'txt', or 'csv'.");
            if (request.Workbook.HasValue && (kind != "spreadsheet" || !string.IsNullOrWhiteSpace(request.Content)))
                return CreateFailure("Use workbook in place of content for a typed XLSX spreadsheet.");
            if (!request.Workbook.HasValue && string.IsNullOrWhiteSpace(request.Content))
                return CreateFailure("content is required.");
            if (targetIndex < 0 || targetIndex >= pages.Count)
                return CreateFailure($"The publication has {pages.Count} page(s); page {request.TargetPage} does not exist.");

            // CSV is a spreadsheet download: the publication always receives the native XLSX spreadsheet object.
            var isSpreadsheet = kind is "spreadsheet" or "csv";
            var title = string.IsNullOrWhiteSpace(request.Title) ? (isSpreadsheet ? "AI spreadsheet" : "AI text") : request.Title.Trim();
            var normalizedCsv = string.Empty;
            byte[] bytes = [];
            PublisherWorkbookVerification? workbook = null;
            byte[] storyContent = [];
            var storyPreview = string.Empty;
            // Validate and build the document bytes before mutating the publication.
            if (isSpreadsheet)
            {
                if (request.Workbook is { } definition)
                {
                    var verified = spreadsheets.CreateVerifiedWorkbook(definition);
                    bytes = verified.Bytes;
                    workbook = verified.Verification;
                }
                else
                {
                    normalizedCsv = NormalizeCsv(request.Content);
                    bytes = spreadsheets.CreateXlsxFromCsv(normalizedCsv);
                    spreadsheets.ValidateWorkbookContent(bytes, SpreadsheetStorageFormat.Xlsx);
                }
            }
            else
            {
                if (request.UseMarkdown && (kind != "text" || request.Transcript != null))
                    return CreateFailure("Formatted text needs a new, editable Story without a verified verbatim transcript.");
                storyContent = request.UseMarkdown ? richText.CreateOpenXmlFromMarkdown(request.Content) :
                    richText.CreateOpenXmlFromPlainText(request.Content);
                if (request.Transcript is not null && richText.ReadGeneratedPlainText(storyContent) != request.Content)
                    return CreateFailure("The generated Story did not preserve the exact approved transcript.");
                storyPreview = request.UseMarkdown ? files.CreateOpenXmlPreviewHtml(storyContent, title) :
                    "<p>" + WebUtility.HtmlEncode(request.Content).Replace("\r\n", "\n", StringComparison.Ordinal).Replace("\n", "<br/>", StringComparison.Ordinal) + "</p>";
            }

            var publicationId = editor.Document.Id;
            var targetPageId = pages[targetIndex].Id;
            if (request.ExpectedPageId is Guid expected && targetPageId != expected)
                return CreateFailure("The target page changed. Select the intended publication page again.");
            var documentBytes = kind switch
            {
                "spreadsheet" => bytes,
                "csv" => new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(normalizedCsv),
                // Plain text is returned exactly as requested (UTF-8) instead of round-tripping through the layout engine.
                "txt" => new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(request.Content),
                "text" => storyContent,
                // The approved plain-text Story already exists as native OpenXML. Rendering it on the
                // server avoids depending on animation frames in a background browser tab.
                "pdf" => ExportApprovedStoryPdf(request.Content),
                _ => await exportStoryAsync(storyContent, kind).ConfigureAwait(true)
            };
            var fileLimit = Math.Max(1, organicOptions.Value.MediaTools.MaximumTransferFileBytes);
            if (documentBytes.Length > fileLimit)
                return CreateFailure("The document exceeds OrganicPlugins:MediaTools:MaximumTransferFileBytes. Reduce the content or review the configured limit.");

            if (editor.Document.Id != publicationId || targetIndex >= editor.Document.Pages.Count ||
                editor.Document.Pages[targetIndex].Id != targetPageId)
                return CreateFailure("The publication or target page changed while exporting the document.");

            var destination = editor.Document.Pages[targetIndex];
            var width = isSpreadsheet ? EditorStateService.SheetWidth : EditorStateService.TextFrameWidth;
            var height = isSpreadsheet ? EditorStateService.SheetHeight : EditorStateService.TextFrameHeight;
            var slot = FreeSlot(destination, width, height);
            PublicationPage? newPage = null;
            if (slot is null)
            {
                // A page-bound approval cannot be silently redirected. Flexible orders authorize
                // one extra page in this publication, never a different open publication.
                if (request.ExpectedPageId.HasValue || request.TargetPage.HasValue || request.Transcript != null)
                    return CreateFailure("No clear space on the approved page. Select a different page and review a new order.");
                newPage = editor.PrepareNextPage(destination);
                slot = FreeSlot(newPage, width, height);
                if (slot is null)
                    return CreateFailure("No clear space on a new page of this size with the shared components. No page was added.");
                targetIndex = editor.Document.Pages.Count;
                targetPageId = newPage.Id;
            }
            var centerX = slot.X + width / 2;
            var centerY = slot.Y + height / 2;

            var result = new PublisherDocumentCreateResult
            {
                Success = true, ObjectId = request.ApprovedWorkbookOperation is null ? Guid.Empty : Guid.NewGuid(), Kind = kind, Title = title, Page = targetIndex + 1, Presentation = presentation,
                PublicationId = publicationId, PageId = targetPageId,
                SessionId = request.ApprovedWorkbookOperation?.SessionId ?? Guid.Empty,
                DocumentBytes = documentBytes,
                Workbook = workbook,
                Transcript = request.Transcript,
                Message = newPage != null ? $"Created on new page {targetIndex + 1} because the selected page was full." : presentation == "visible"
                    ? "Created and selected in the open publication. The native editor dialog is not opened automatically."
                    : "Created silently on the requested page; the user's page and selection were kept."
            };
            if (request.ApprovedWorkbookOperation is { } operation)
                documentCreations.PrepareWorkbook(operation, result);

            var previousPageId = editor.SelectedPageId;
            var previousElementId = editor.SelectedElementId;
            if (newPage == null && targetPageId != editor.SelectedPageId) editor.SelectPage(targetPageId);
            PublicationElement created;
            if (isSpreadsheet)
            {
                var fileName = new string(title.Where(character => char.IsLetterOrDigit(character) || character is ' ' or '-' or '_').ToArray()).Trim();
                var workbookFileName = (fileName.Length == 0 ? "AI spreadsheet" : fileName) + ".xlsx";
                created = editor.AddSpreadsheet(bytes, workbookFileName, SpreadsheetStorageFormat.Xlsx, centerX, centerY,
                    result.ObjectId == Guid.Empty ? null : result.ObjectId, title, newPage, presentation == "silent");
            }
            else
            {
                created = editor.AddText(centerX, centerY, storyContent, storyPreview, title, request.Transcript, newPage, presentation == "silent");
            }
            created.Name = title;
            result.ObjectId = created.Id;
            if (presentation == "silent" && previousPageId != editor.SelectedPageId)
            {
                editor.SelectPage(previousPageId);
                editor.SelectElement(previousElementId);
            }
            if (workbook is not null || request.Transcript is not null)
            {
                var document = editor.Document;
                await recovery.SaveAsync(document.Id, document.Name, document.ModifiedUtc, files.Serialize(document)).ConfigureAwait(true);
            }
            logger.LogInformation("Approved 1-Wire document creation added a {Kind} object on page {Page} ({Presentation}).", kind, targetIndex + 1, presentation);
            return result;
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception exception)
        {
            logger.LogError("Approved 1-Wire document creation failed ({Type}).", exception.GetType().Name);
            return CreateFailure("The content was rejected or could not be inserted: " + exception.Message);
        }
    }

    /// <summary>Reject the layout service's best-effort fallback if it overlaps a visible object or clips the native frame.</summary>
    /// <param name="page">Current or detached destination page.</param>
    /// <param name="width">Required frame width in millimetres.</param>
    /// <param name="height">Required frame height in millimetres.</param>
    /// <returns>A clear rectangle or null when the full frame does not fit.</returns>
    private PublicationCanvasBounds? FreeSlot(PublicationPage page, double width, double height)
    {
        try
        {
            var slot = layout.FindAvailablePlacement(page.Elements, width, height, page.WidthMm, page.HeightMm);
            if (slot.Width < width || slot.Height < height || slot.X < 0 || slot.Y < 0 ||
                slot.X + width > page.WidthMm || slot.Y + height > page.HeightMm ||
                page.Elements.Any(other => other.Visible && other.X < slot.X + width && other.X + other.Width > slot.X &&
                    other.Y < slot.Y + height && other.Y + other.Height > slot.Y))
                return null;
            return slot;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError("Document layout check failed ({Type}).", ex.GetType().Name);
            throw;
        }
    }

    /// <summary>Builds a failed creation result.</summary>
    /// <param name="message">Explanation of why nothing was created.</param>
    /// <returns>A failure result carrying the message.</returns>
    private PublisherDocumentCreateResult CreateFailure(string message)
    {
        try
        {
            return new PublisherDocumentCreateResult { Success = false, Message = message };
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Could not build the document creation failure result.");
            throw;
        }
    }

    /// <summary>Normalizes CSV or an ordinary Markdown table to a CSV document, without running AI-supplied code.</summary>
    /// <param name="value">Raw proposed tabular content.</param>
    /// <returns>CSV document text for the existing spreadsheet validator.</returns>
    private string NormalizeCsv(string value)
    {
        try
        {
            var trimmed = value.Trim();
            if (trimmed.StartsWith("```", StringComparison.Ordinal))
            {
                var line = trimmed.IndexOf('\n');
                var last = trimmed.LastIndexOf("```", StringComparison.Ordinal);
                if (line >= 0 && last > line) trimmed = trimmed[(line + 1)..last].Trim();
            }
            var lines = trimmed.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
            if (lines.Length > 1 && lines.All(line => line.TrimStart().StartsWith('|')))
            {
                var rows = lines.Select(line => line.Trim().Trim('|').Split('|').Select(cell => cell.Trim()).ToArray())
                    .Where(cells => !cells.All(cell => cell.Length > 0 && cell.All(c => c is '-' or ':' or ' ')))
                    .Select(cells => string.Join(",", cells.Select(cell => "\"" + cell.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"")));
                trimmed = string.Join("\n", rows);
            }
            if (string.IsNullOrWhiteSpace(trimmed)) throw new InvalidDataException("AI spreadsheet result was empty.");
            return trimmed;
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Could not normalize AI spreadsheet output.");
            throw;
        }
    }
}
