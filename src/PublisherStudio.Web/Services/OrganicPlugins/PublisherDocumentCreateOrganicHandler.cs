using System.Security.Cryptography;
using System.Text.Json;
using TextEncoding = global::System.Text.Encoding;
using Microsoft.Extensions.Options;
using PublisherStudio.BusinessObjects;

namespace PublisherStudio.Services.OrganicPlugins;

/// <summary>Creates a new native spreadsheet or text object in an open publication after the user approved the request in PublisherStudio.</summary>
/// <param name="registry">Registry of open interactive editor sessions that owns the circuit-scoped editor state.</param>
/// <param name="options">Organic plugin settings; the document creation limits are read from <c>OrganicPlugins:DocumentCreation</c>.</param>
/// <param name="transfers">Stores large results for approved 1-Wire downloads.</param>
/// <param name="creations">Persists the approved request and its exact native receipt.</param>
/// <param name="logger">Service-owned structured diagnostics for the capability operation.</param>
public sealed class PublisherDocumentCreateOrganicHandler(IPublisherEditorSessionRegistry registry, IOptions<OrganicPluginOptions> options,
    OrganicFileTransferStore transfers, OrganicDocumentCreationStore creations, ILogger<PublisherDocumentCreateOrganicHandler> logger) : IOrganicExecutableCapabilityHandler
{
    private readonly JsonSerializerOptions transcriptJson = new(JsonSerializerDefaults.Web);

    /// <summary>Gets the catalog identifier served by this execution handler.</summary>
    /// <value>Exact capability key.</value>
    public string CapabilityKey => OrganicDocumentCreationStore.Capability;

    /// <summary>Validates the typed parameters and hands the creation to the owning editor circuit.</summary>
    /// <param name="envelope">Already approved work envelope containing typed Parameters.</param>
    /// <param name="cancellationToken">Cancels the wait for the editor.</param>
    /// <returns>The created object id, kind, title, page and presentation. A failure is raised as an error so the work item reports it.</returns>
    public async Task<object> ExecuteAsync(OrganicWireEnvelope envelope, CancellationToken cancellationToken = default)
    {
        try
        {
            if (envelope.Properties is null ||
                !envelope.Properties.TryGetValue("Parameters", out var parameters) ||
                parameters.ValueKind != JsonValueKind.Object)
                throw new ArgumentException("Document creation requires typed Parameters (kind and either content or workbook).");
            var request = new PublisherDocumentCreateRequest
            {
                Kind = ReadString(parameters, "kind"),
                Title = ReadString(parameters, "title"),
                Content = ReadString(parameters, "content"),
                UseMarkdown = ReadString(parameters, "contentFormat") == "markdown",
                Presentation = ReadString(parameters, "presentation"),
                TargetPage = parameters.TryGetProperty("page", out var page) && page.ValueKind == JsonValueKind.Number && page.TryGetInt32(out var pageNumber) ? pageNumber : null
            };
            if (request.UseMarkdown && request.Kind != "text")
                throw new ArgumentException("Only a Word Story can accept Markdown.");
            if (parameters.TryGetProperty("targetPageId", out var targetPage))
            {
                if (targetPage.ValueKind != JsonValueKind.String || !targetPage.TryGetGuid(out var pageId) || pageId == Guid.Empty ||
                    !Guid.TryParse(ReadString(parameters, "publicationId"), out var documentId) || documentId == Guid.Empty ||
                    !Guid.TryParse(ReadString(parameters, "sessionId"), out var targetSession) || targetSession == Guid.Empty ||
                    request.TargetPage is null or < 1)
                    throw new ArgumentException("Page delivery requires a specific session, publication and page.");
                request.ExpectedPublicationId = documentId;
                request.ExpectedPageId = pageId;
            }
            if (parameters.TryGetProperty("workbook", out var workbook))
            {
                if (workbook.ValueKind != JsonValueKind.Object)
                    throw new ArgumentException("workbook must be a typed worksheet object.");
                if (!string.Equals(request.Kind.Trim(), "spreadsheet", StringComparison.OrdinalIgnoreCase) ||
                    !string.IsNullOrWhiteSpace(request.Content))
                    throw new ArgumentException("Use workbook in place of content for a typed XLSX spreadsheet.");
                request.Workbook = workbook.Clone();
            }
            var limits = options.Value.DocumentCreation;
            var maximumContentCharacters = Math.Max(1, limits.MaximumContentCharacters);
            if (request.Content.Length > maximumContentCharacters)
                throw new ArgumentException($"The content has {request.Content.Length} characters; the configured limit OrganicPlugins:DocumentCreation:MaximumContentCharacters is {maximumContentCharacters}.");
            var maximumTitleCharacters = Math.Max(1, limits.MaximumTitleCharacters);
            if (request.Title.Length > maximumTitleCharacters) request.Title = request.Title[..maximumTitleCharacters];
            if (request.Workbook is { } definition && definition.GetRawText().Length > maximumContentCharacters)
                throw new ArgumentException($"The workbook exceeds the configured OrganicPlugins:DocumentCreation:MaximumContentCharacters limit of {maximumContentCharacters}.");
            cancellationToken.ThrowIfCancellationRequested();
            var sessionId = ReadString(parameters, "sessionId");
            var requestedSessionId = Guid.Empty;
            if (!string.IsNullOrWhiteSpace(sessionId) && (!Guid.TryParse(sessionId, out requestedSessionId) || requestedSessionId == Guid.Empty))
                throw new ArgumentException("The sessionId does not match an open PublisherStudio editor session. Call publisher.sessions.list for current ids.");

            if (parameters.TryGetProperty("transcript", out var transcript))
            {
                if (requestedSessionId == Guid.Empty || request.TargetPage is null or < 1 ||
                    !Guid.TryParse(ReadString(parameters, "publicationId"), out var publication) || publication == Guid.Empty ||
                    !string.Equals(request.Kind.Trim(), "text", StringComparison.OrdinalIgnoreCase) || request.Workbook is not null ||
                    string.IsNullOrWhiteSpace(request.Content) || request.Content.Contains('\r') ||
                    transcript.ValueKind != JsonValueKind.Object || transcript.Deserialize<PublisherGraftTranscript>(transcriptJson) is not { } source ||
                    source.JobId == Guid.Empty || source.TestDeploymentId == Guid.Empty ||
                    !string.Equals(source.ModelId, "openai/whisper-tiny", StringComparison.Ordinal) ||
                    source.ModelRevision is not { Length: 40 } || !source.ModelRevision.All(char.IsAsciiHexDigit) ||
                    string.IsNullOrWhiteSpace(source.Language) || source.Language.Length > 40 ||
                    !IsSha256(source.CheckpointSha256) || !IsSha256(source.AdapterSha256) ||
                    !IsSha256(source.ApprovalSha256) || !IsSha256(source.AudioSha256) ||
                    !string.Equals(source.TranscriptSha256, Convert.ToHexString(SHA256.HashData(TextEncoding.UTF8.GetBytes(request.Content))), StringComparison.OrdinalIgnoreCase))
                    throw new ArgumentException("Verified transcript delivery requires the exact target session, publication, page, and approved Whisper text and source identities.");
                request.Transcript = source;
                request.ExpectedPublicationId = publication;
            }

            static bool IsSha256(string? value) => value is { Length: 64 } && value.All(char.IsAsciiHexDigit);

            if (await creations.ClaimAsync(envelope, requestedSessionId, request, cancellationToken).ConfigureAwait(false) is { } previous)
            {
                if (previous.WorkbookBytes is not null)
                    return creations.OfferWorkbook(previous, transfers);
                var prior = previous.Receipt;
                if (previous.StoryBytes is { Length: > 0 } story)
                    return creations.OfferStory(prior, story, transfers);
                var replay = new Dictionary<string, object?> { ["Kind"] = prior.Kind };
                replay["Success"] = true;
                replay["SessionId"] = prior.SessionId;
                replay["PublicationId"] = prior.PublicationId;
                replay["PageId"] = prior.PageId;
                replay["ObjectId"] = prior.ObjectId;
                replay["Page"] = prior.Page;
                replay["Presentation"] = prior.Presentation;
                replay[OrganicDocumentCreationStore.ReceiptProperty] = prior;
                replay["Message"] = "The original document creation is confirmed. The original file download is available only from its initial result.";
                return replay;
            }

            if (request.Workbook.HasValue)
                request.ApprovedWorkbookOperation = new(envelope.MessageId, envelope.CorrelationId, envelope.SourcePeerId, requestedSessionId);
            OrganicDocumentCreationStore.Receipt? receipt = null;
            var result = await registry.CreateAsync(sessionId, request, cancellationToken,
                created => receipt = creations.Complete(envelope, requestedSessionId, created)).ConfigureAwait(false);
            if (!result.Success)
                throw new InvalidOperationException(result.Message);
            logger.LogInformation("Approved organic document creation produced a {Kind} object on page {Page}.", result.Kind, result.Page);
            if (result.Workbook is not null && receipt is not null)
                return creations.OfferWorkbook(new(receipt, result.DocumentBytes, result.Title, result.Message), transfers);
            var offered = result.DocumentBytes is { Length: > 0 } bytes
                ? transfers.Offer(envelope.SourcePeerId, bytes, result.Kind, "application/octet-stream", string.Empty)
                : new Dictionary<string, object?> { ["Kind"] = result.Kind };
            offered["Success"] = result.Success;
            offered["SessionId"] = result.SessionId;
            offered["PublicationId"] = result.PublicationId;
            offered["PageId"] = result.PageId;
            offered["ObjectId"] = result.ObjectId;
            offered["Title"] = result.Title;
            offered["Page"] = result.Page;
            offered["Presentation"] = result.Presentation;
            offered["Message"] = result.Message;
            offered[OrganicDocumentCreationStore.ReceiptProperty] = receipt;
            return offered;
        }
        catch (Exception exception)
        {
            if (exception is OperationCanceledException)
                logger.LogDebug(exception, "Approved organic document creation was canceled.");
            else
                logger.LogError(exception, "Approved organic document creation failed.");
            throw;
        }
    }

    /// <summary>Reads an optional string parameter.</summary>
    /// <param name="parameters">The Parameters object.</param>
    /// <param name="name">Property name to read.</param>
    /// <returns>The string value, or an empty string when absent.</returns>
    private string ReadString(JsonElement parameters, string name)
    {
        try
        {
            return parameters.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
                ? value.GetString() ?? string.Empty
                : string.Empty;
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Could not read organic document creation parameter {Name}.", name);
            throw;
        }
    }
}
