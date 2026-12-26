using System.Text.Json;
using System.Text.Json.Serialization;

namespace PublisherStudio.BusinessObjects;

/// <summary>
/// Carries an approved request from a linked peer to create one new native spreadsheet or text object in an open publication.
/// </summary>
public sealed class PublisherDocumentCreateRequest
{
    /// <summary>Gets or sets the kind of document to create: "spreadsheet" or "text".</summary>
    /// <value>The requested kind name.</value>
    public string Kind { get; set; } = string.Empty;

    /// <summary>Gets or sets the title used as the element name and, for spreadsheets, as the file name.</summary>
    /// <value>The requested title.</value>
    public string Title { get; set; } = string.Empty;

    /// <summary>Gets or sets the content: CSV (or a Markdown table) for a spreadsheet, plain text for a text object.</summary>
    /// <value>The delivered content.</value>
    public string Content { get; set; } = string.Empty;

    /// <summary>Apply the native Story Markdown importer only to explicitly reviewed Word drafts.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool UseMarkdown { get; set; }

    /// <summary>Gets or sets the approved typed worksheet in place of legacy CSV content.</summary>
    /// <value>The signed workbook object, or null for a legacy request.</value>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public JsonElement? Workbook { get; set; }

    /// <summary>Gets or sets the presentation: "visible" selects the new object for the user, "silent" keeps the current page and selection.</summary>
    /// <value>The presentation name.</value>
    public string Presentation { get; set; } = "visible";

    /// <summary>Gets or sets the optional one-based target page; null permits the current page or one new page in the same publication when full.</summary>
    /// <value>The one-based page number or null.</value>
    public int? TargetPage { get; set; }

    /// <summary>Source identity of a verified transcript sent over the protected document route.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public PublisherGraftTranscript? Transcript { get; set; }

    /// <summary>Exact publication approved for verified transcript insertion.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Guid? ExpectedPublicationId { get; set; }

    /// <summary>Approved main publication page. A changed or removed page must never receive the insertion.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public Guid? ExpectedPageId { get; set; }

    [JsonIgnore]
    internal PublisherApprovedWorkbookOperation? ApprovedWorkbookOperation { get; set; }
}

/// <summary>Internal ownership of an approved typed workbook through the receiving editor circuit.</summary>
internal sealed record PublisherApprovedWorkbookOperation(Guid MessageId, Guid CorrelationId, string PeerId,
    Guid RequestedSessionId, Guid SessionId = default);
