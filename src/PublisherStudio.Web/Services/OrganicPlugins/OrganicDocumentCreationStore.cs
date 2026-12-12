using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.DataProtection;
using PublisherStudio.BusinessObjects;

namespace PublisherStudio.Services.OrganicPlugins;

/// <summary>Persists approved document creation claims and their exact native results.</summary>
/// <param name="protectionProvider">PublisherStudio's persistent application data protection provider.</param>
/// <param name="recovery">Owns native local recovery snapshots.</param>
/// <param name="files">Reads the native publication representation for workbook verification.</param>
/// <param name="logger">Reports storage diagnostics without document content.</param>
public sealed class OrganicDocumentCreationStore(IDataProtectionProvider protectionProvider, PublicationRecoveryService recovery,
    PublicationFileService files, ILogger<OrganicDocumentCreationStore> logger)
{
    internal const string Capability = "publisher.document.create";
    internal const string ReceiptProperty = "DocumentCreation";
    internal const string WorkbookMimeType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    private readonly string directory = PublisherApplicationDataPaths.ResolveUserPath("OrganicPlugins", "DocumentCreations");
    private readonly IDataProtector protector = protectionProvider.CreateProtector("PublisherStudio.OrganicDocumentCreations.v1");
    private readonly object commitGate = new();

    internal OrganicDocumentCreationStore(IDataProtectionProvider protectionProvider, PublicationRecoveryService recovery,
        PublicationFileService files, ILogger<OrganicDocumentCreationStore> logger, string storageDirectory)
        : this(protectionProvider, recovery, files, logger)
    {
        directory = Path.GetFullPath(storageDirectory);
    }

    internal bool RequiresProtectedDocumentRequest(OrganicWireEnvelope envelope)
    {
        try
        {
            return string.Equals(envelope.CapabilityKey, Capability, StringComparison.OrdinalIgnoreCase) &&
                envelope.Properties is not null && envelope.Properties.TryGetValue("Parameters", out var parameters) &&
                parameters.ValueKind == JsonValueKind.Object &&
                (parameters.TryGetProperty("workbook", out _) || parameters.TryGetProperty("transcript", out _));
        }
        catch (Exception exception)
        {
            logger.LogWarning("Could not identify a protected document request ({ErrorType}).", exception.GetType().Name);
            throw;
        }
    }

    // Frontend preflight only. The handler still authenticates the request and verifies the claim at execution.
    internal async Task<string?> ApprovalTargetWarningAsync(OrganicWireEnvelope envelope, IPublisherEditorSessionRegistry sessions)
    {
        try
        {
            if (!RequiresProtectedDocumentRequest(envelope))
                return null;
            var parameters = envelope.Properties!["Parameters"];
            if (!parameters.TryGetProperty("sessionId", out var session))
                return null;
            if (session.ValueKind != JsonValueKind.String || !session.TryGetGuid(out var id) || id == Guid.Empty)
                return "This request has an invalid editor identity. Request a new delivery from the intended publication.";

            // Existing receipts remain recoverable after the original editor is gone.
            if (Read(envelope.MessageId) is { } entry && Matches(entry, envelope.SourcePeerId, envelope.CorrelationId, id))
                return null;
            var target = (await sessions.GetSessionsAsync().ConfigureAwait(false)).SingleOrDefault(item => item.Id == id);
            if (target is null)
                return "The selected editor is unavailable. Bring its tab to the front and retry. If it reloaded, restore the publication, refresh open editors and send a new request. This request is still pending.";
            if (parameters.TryGetProperty("publicationId", out var publication) &&
                (publication.ValueKind != JsonValueKind.String || !publication.TryGetGuid(out var publicationId) || publicationId != target.PublicationId))
                return "The selected publication changed. Check the original document before requesting a new delivery.";
            if (parameters.TryGetProperty("page", out var page) &&
                (page.ValueKind != JsonValueKind.Number || !page.TryGetInt32(out var number) || number < 1 || number > target.PageCount))
                return "The requested page is unavailable. Check the intended page and request a new delivery.";
            return null;
        }
        catch (Exception exception)
        {
            logger.LogWarning("Could not verify the requested editor before approval ({ErrorType}).", exception.GetType().Name);
            return "The editor could not be checked. This request is still pending. Try again after checking the publication.";
        }
    }

    internal async Task<CompletedCreation?> ClaimAsync(OrganicWireEnvelope envelope, Guid requestedSessionId,
        PublisherDocumentCreateRequest request, CancellationToken cancellationToken)
    {
        if (envelope.MessageId == Guid.Empty || envelope.CorrelationId == Guid.Empty ||
            string.IsNullOrWhiteSpace(envelope.SourcePeerId))
            throw new ArgumentException("Document creation requires a complete authenticated request identity.");

        var claim = new Entry(envelope.MessageId, envelope.CorrelationId, envelope.SourcePeerId, requestedSessionId,
            Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(request))), null,
            WorkbookInputSha256: request.Workbook is { } workbook
                ? Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(workbook)))
                : null, ApprovedTranscript: request.Transcript, ApprovedPublicationId: request.ExpectedPublicationId);
        var existing = Read(claim.RequestMessageId);
        if (existing is null)
        {
            try
            {
                Write(claim, overwrite: false);
                logger.LogDebug("Claimed document creation request {RequestMessageId}.", claim.RequestMessageId);
                return null;
            }
            catch (IOException)
            {
                existing = Read(claim.RequestMessageId);
                if (existing is null)
                    throw;
            }
        }

        if (existing.CorrelationId != claim.CorrelationId || existing.RequestedSessionId != claim.RequestedSessionId ||
            !string.Equals(existing.PeerId, claim.PeerId, StringComparison.OrdinalIgnoreCase) || existing.RequestDigest != claim.RequestDigest)
            throw new InvalidOperationException("The document creation identifier belongs to a different request.");

        existing = await RecoverPreparedWorkbookAsync(existing, cancellationToken).ConfigureAwait(false);
        var receipt = existing.Receipt ?? throw new InvalidOperationException(
            "The exact document creation was already started and its outcome is unconfirmed. Check the original publication before attempting another creation.");
        VerifyWorkbookBytes(receipt.Workbook, existing.WorkbookBytes);
        return new CompletedCreation(receipt, existing.WorkbookBytes, existing.WorkbookTitle, existing.WorkbookMessage);
    }

    internal void PrepareWorkbook(PublisherApprovedWorkbookOperation operation, PublisherDocumentCreateResult result)
    {
        try
        {
            lock (commitGate)
            {
                var entry = Read(operation.MessageId);
                if (entry is null || entry.PreparedWorkbook is not null || entry.Receipt is not null ||
                    !Matches(entry, operation.PeerId, operation.CorrelationId, operation.RequestedSessionId) ||
                    result.SessionId != operation.SessionId || result.Workbook is null || entry.WorkbookInputSha256 != result.Workbook.ContentSha256)
                    throw new InvalidOperationException("The editor could not prepare the original approved workbook operation.");
                VerifyWorkbookBytes(result.Workbook, result.DocumentBytes);
                var prepared = CreateReceipt(entry, result);
                Write(entry with { PreparedWorkbook = prepared, WorkbookTitle = result.Title, WorkbookMessage = result.Message }, overwrite: true);
            }
        }
        catch (Exception exception)
        {
            logger.LogWarning("Could not prepare approved workbook operation {RequestMessageId}: {ErrorType}.", operation.MessageId, exception.GetType().Name);
            throw;
        }
    }

    internal Receipt Complete(OrganicWireEnvelope envelope, Guid requestedSessionId, PublisherDocumentCreateResult result)
    {
        try
        {
            lock (commitGate)
            {
                var entry = Read(envelope.MessageId);
                if (entry is null || !Matches(entry, envelope.SourcePeerId, envelope.CorrelationId, requestedSessionId))
                    throw new InvalidOperationException("Document creation could not resolve its original claim.");
                var workbookBytes = result.Workbook is not null ? result.DocumentBytes : null;
                VerifyWorkbookBytes(result.Workbook, workbookBytes);
                if (entry.ApprovedTranscript != result.Transcript ||
                    (entry.ApprovedPublicationId is { } approvedPublication && approvedPublication != result.PublicationId))
                    throw new InvalidOperationException("The saved transcript did not match the approved source and publication.");

                var receipt = CreateReceipt(entry, result);
                if (entry.Receipt is { } original)
                {
                    if (result.Workbook is not null && original == receipt)
                        return original;
                    throw new InvalidOperationException("A different receipt already exists for the original document creation.");
                }
                if (result.Workbook is not null && (entry.PreparedWorkbook != receipt || entry.WorkbookTitle != result.Title || entry.WorkbookMessage != result.Message))
                    throw new InvalidOperationException("The saved workbook did not match the originally prepared receipt.");

                Write(entry with { Receipt = receipt, WorkbookBytes = workbookBytes, PreparedWorkbook = null }, overwrite: true);
                return receipt;
            }
        }
        catch (Exception exception)
        {
            logger.LogWarning("Could not confirm document creation request {RequestMessageId}: {ErrorType}.",
                envelope.MessageId, exception.GetType().Name);
            throw;
        }
    }

    internal async Task<Dictionary<string, JsonElement>?> GetStatusPropertiesAsync(string peerId, Guid messageId, Guid correlationId,
        Guid requestedSessionId, bool authenticated, OrganicFileTransferStore transfers, JsonSerializerOptions json, CancellationToken cancellationToken = default)
    {
        try
        {
            var entry = Read(messageId);
            if (entry is null || !Matches(entry, peerId, correlationId, requestedSessionId) ||
                ((entry.WorkbookInputSha256 is not null || entry.Receipt?.Workbook is not null || entry.ApprovedTranscript is not null) && !authenticated))
                return null;

            entry = await RecoverPreparedWorkbookAsync(entry, cancellationToken).ConfigureAwait(false);
            if (entry.Receipt is not { } receipt) return null;
            VerifyWorkbookBytes(receipt.Workbook, entry.WorkbookBytes);
            var properties = new Dictionary<string, JsonElement>
            {
                [ReceiptProperty] = JsonSerializer.SerializeToElement(receipt, json)
            };
            if (entry.WorkbookBytes is null) return properties;

            try
            {
                var offered = OfferWorkbook(new(receipt, entry.WorkbookBytes, entry.WorkbookTitle, entry.WorkbookMessage), transfers);
                properties["Status"] = JsonSerializer.SerializeToElement(nameof(OrganicWorkStatus.Completed), json);
                properties["ResultJson"] = JsonSerializer.SerializeToElement(JsonSerializer.Serialize(offered, json), json);
            }
            catch (InvalidOperationException exception)
            {
                logger.LogWarning("A verified workbook was saved but could not be offered for request {RequestMessageId}: {ErrorType}.",
                    messageId, exception.GetType().Name);
                properties["WorkbookArtifactError"] = JsonSerializer.SerializeToElement(exception.Message, json);
            }
            return properties;
        }
        catch (Exception exception)
        {
            logger.LogWarning("Could not read document creation request {RequestMessageId}: {ErrorType}.",
                messageId, exception.GetType().Name);
            throw;
        }
    }

    private async Task<Entry> RecoverPreparedWorkbookAsync(Entry entry, CancellationToken cancellationToken)
    {
        try
        {
            if (entry.Receipt is not null || entry.PreparedWorkbook is not { Workbook: { } workbook } prepared ||
                entry.WorkbookInputSha256 != workbook.ContentSha256)
                return entry;
            var snapshot = await recovery.ReadDocumentJsonAsync(prepared.PublicationId, cancellationToken).ConfigureAwait(false);
            if (string.IsNullOrEmpty(snapshot)) return entry;

            var bytes = files.ReadRecoveryWorkbook(snapshot, prepared.PublicationId, prepared.PageId, prepared.ObjectId, entry.WorkbookTitle);
            if (bytes is null) return entry;
            VerifyWorkbookBytes(workbook, bytes);

            lock (commitGate)
            {
                var current = Read(entry.RequestMessageId);
                if (current is { Receipt: var confirmed } && confirmed == prepared) return current;
                if (current is null || current.Receipt is not null || current.PreparedWorkbook != prepared || current.RequestDigest != entry.RequestDigest)
                    return entry;
                var recovered = current with { Receipt = prepared, WorkbookBytes = bytes, PreparedWorkbook = null };
                Write(recovered, overwrite: true);
                logger.LogInformation("Recovered workbook creation {RequestMessageId} from its verified native snapshot.", entry.RequestMessageId);
                return recovered;
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogWarning("The saved workbook effect for request {RequestMessageId} remains unconfirmed: {ErrorType}.",
                entry.RequestMessageId, exception.GetType().Name);
            return entry;
        }
    }

    private Receipt CreateReceipt(Entry entry, PublisherDocumentCreateResult result)
    {
        try
        {
            if (!result.Success || result.SessionId == Guid.Empty || result.PublicationId == Guid.Empty ||
                result.PageId == Guid.Empty || result.ObjectId == Guid.Empty ||
                (entry.RequestedSessionId != Guid.Empty && entry.RequestedSessionId != result.SessionId))
                throw new InvalidOperationException("The editor did not confirm the exact document creation identities.");
            return new Receipt(entry.RequestMessageId, entry.CorrelationId, entry.PeerId, entry.RequestedSessionId,
                result.SessionId, result.PublicationId, result.PageId, result.ObjectId, result.Kind, result.Page, result.Presentation, result.Workbook, result.Transcript);
        }
        catch (Exception exception)
        {
            logger.LogWarning("Could not bind workbook or document identities to request {RequestMessageId}: {ErrorType}.",
                entry.RequestMessageId, exception.GetType().Name);
            throw;
        }
    }

    private bool Matches(Entry entry, string peerId, Guid correlationId, Guid requestedSessionId)
    {
        try
        {
            return entry.CorrelationId == correlationId && entry.RequestedSessionId == requestedSessionId &&
                string.Equals(entry.PeerId, peerId, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception exception)
        {
            logger.LogWarning("Could not compare approved document request ownership ({ErrorType}).", exception.GetType().Name);
            throw;
        }
    }

    internal Dictionary<string, object?> OfferWorkbook(CompletedCreation completed, OrganicFileTransferStore transfers)
    {
        try
        {
            var receipt = completed.Receipt;
            var bytes = completed.WorkbookBytes ?? throw new InvalidOperationException("The approved result has no verified workbook.");
            var offered = transfers.Offer(receipt.PeerId, bytes, receipt.Kind, WorkbookMimeType, "workbook.xlsx");
            offered["Success"] = true;
            offered["SessionId"] = receipt.SessionId;
            offered["PublicationId"] = receipt.PublicationId;
            offered["PageId"] = receipt.PageId;
            offered["ObjectId"] = receipt.ObjectId;
            offered["Title"] = completed.Title;
            offered["Page"] = receipt.Page;
            offered["Presentation"] = receipt.Presentation;
            offered["Message"] = completed.Message;
            offered[ReceiptProperty] = receipt;
            return offered;
        }
        catch (Exception exception)
        {
            logger.LogWarning("Could not re-offer a verified workbook result ({ErrorType}).", exception.GetType().Name);
            throw;
        }
    }

    private void VerifyWorkbookBytes(PublisherWorkbookVerification? workbook, byte[]? bytes)
    {
        try
        {
            if (workbook is null && bytes is null) return;
            if (workbook is null || bytes is not { Length: > 0 } ||
                !string.Equals(workbook.Sha256, Convert.ToHexString(SHA256.HashData(bytes)), StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("The saved workbook bytes do not match the verified document receipt.");
        }
        catch (Exception exception)
        {
            logger.LogWarning("Could not validate a saved workbook receipt ({ErrorType}).", exception.GetType().Name);
            throw;
        }
    }

    private Entry? Read(Guid id)
    {
        try
        {
            var data = File.ReadAllBytes(Path.Combine(directory, $"{id:N}.receipt"));
            var entry = JsonSerializer.Deserialize<Entry>(protector.Unprotect(data));
            return entry?.RequestMessageId == id ? entry
                : throw new InvalidDataException("The persisted document creation has an unexpected request identifier.");
        }
        catch (FileNotFoundException) { return null; }
        catch (DirectoryNotFoundException) { return null; }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or CryptographicException or JsonException)
        {
            logger.LogWarning("Could not load the stored document creation entry {RequestMessageId}: {ErrorType}.",
                id, exception.GetType().Name);
            throw;
        }
    }

    private void Write(Entry entry, bool overwrite)
    {
        Directory.CreateDirectory(directory);
        var temporary = Path.Combine(directory, $"{Guid.NewGuid():N}.tmp");
        var destination = Path.Combine(directory, $"{entry.RequestMessageId:N}.receipt");
        var data = protector.Protect(JsonSerializer.SerializeToUtf8Bytes(entry));
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(data);
                stream.Flush(flushToDisk: true);
            }
            File.Move(temporary, destination, overwrite);
        }
        finally
        {
            try { File.Delete(temporary); }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                logger.LogWarning("Could not remove a temporary document creation receipt: {ErrorType}.", exception.GetType().Name);
            }
        }
    }

    internal sealed record Receipt(Guid RequestMessageId, Guid CorrelationId, string PeerId, Guid RequestedSessionId,
        Guid SessionId, Guid PublicationId, Guid PageId, Guid ObjectId, string Kind, int Page, string Presentation,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] PublisherWorkbookVerification? Workbook = null,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] PublisherGraftTranscript? Transcript = null);

    internal sealed record CompletedCreation(Receipt Receipt, byte[]? WorkbookBytes, string? Title, string? Message);

    private sealed record Entry(Guid RequestMessageId, Guid CorrelationId, string PeerId, Guid RequestedSessionId,
        string RequestDigest, Receipt? Receipt,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] byte[]? WorkbookBytes = null,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? WorkbookTitle = null,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? WorkbookMessage = null,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? WorkbookInputSha256 = null,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Receipt? PreparedWorkbook = null,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] PublisherGraftTranscript? ApprovedTranscript = null,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? ApprovedPublicationId = null);
}
