using System.Text.Json.Serialization;

namespace PublisherStudio.BusinessObjects;

/// <summary>
/// Reports the outcome of an approved document creation request back to the linked peer.
/// </summary>
public sealed class PublisherDocumentCreateResult
{
    /// <summary>Gets or sets a value indicating whether the object was created.</summary>
    /// <value>True when the object exists in the publication.</value>
    public bool Success { get; set; }

    /// <summary>Gets or sets the editor session that performed the operation.</summary>
    /// <value>The resolved session identifier, or an empty identifier on failure.</value>
    public Guid SessionId { get; set; }

    /// <summary>Gets or sets the publication holding the created object.</summary>
    /// <value>The publication identifier, or an empty identifier on failure.</value>
    public Guid PublicationId { get; set; }

    /// <summary>Gets or sets the stable identifier of the page holding the created object.</summary>
    /// <value>The page identifier, or an empty identifier on failure.</value>
    public Guid PageId { get; set; }

    /// <summary>Gets or sets the identifier of the created object, or an empty identifier on failure.</summary>
    /// <value>The created element identifier.</value>
    public Guid ObjectId { get; set; }

    /// <summary>Gets or sets the kind of the created object.</summary>
    /// <value>The kind name.</value>
    public string Kind { get; set; } = string.Empty;

    /// <summary>Gets or sets the title of the created object.</summary>
    /// <value>The object title.</value>
    public string Title { get; set; } = string.Empty;

    /// <summary>Gets or sets the one-based page number that holds the created object.</summary>
    /// <value>The one-based page number, or zero on failure.</value>
    public int Page { get; set; }

    /// <summary>Gets or sets the presentation that was actually applied.</summary>
    /// <value>The applied presentation name.</value>
    public string Presentation { get; set; } = string.Empty;

    /// <summary>Gets or sets the complete XLSX or DOCX returned to the approved requester.</summary>
    /// <value>Open XML document bytes.</value>
    public byte[]? DocumentBytes { get; set; }

    /// <summary>Gets or sets the semantic, file, and approved-input evidence for a typed workbook.</summary>
    /// <value>Evidence obtained after reopening the generated native workbook, or null for other document requests.</value>
    public PublisherWorkbookVerification? Workbook { get; set; }

    /// <summary>Provenance verified against the native Story text.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public PublisherGraftTranscript? Transcript { get; set; }

    /// <summary>Gets or sets a human-readable explanation of the outcome, including what the user must do after a failure.</summary>
    /// <value>The outcome message.</value>
    public string Message { get; set; } = string.Empty;
}
