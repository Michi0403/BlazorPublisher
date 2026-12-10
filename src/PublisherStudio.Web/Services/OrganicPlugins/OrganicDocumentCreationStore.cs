using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.DataProtection;
using PublisherStudio.BusinessObjects;

namespace PublisherStudio.Services.OrganicPlugins;

/// <summary>Persists approved document creation claims and their exact native results.</summary>
/// <param name="protectionProvider">PublisherStudio's persistent application data protection provider.</param>
/// <param name="logger">Reports storage diagnostics without document content.</param>
public sealed class OrganicDocumentCreationStore(IDataProtectionProvider protectionProvider, ILogger<OrganicDocumentCreationStore> logger)
{
    internal const string Capability = "publisher.document.create";
    internal const string ReceiptProperty = "DocumentCreation";
    internal const string WorkbookMimeType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    private readonly string directory = PublisherApplicationDataPaths.ResolveUserPath("OrganicPlugins", "DocumentCreations");
    private readonly IDataProtector protector = protectionProvider.CreateProtector("PublisherStudio.OrganicDocumentCreations.v1");

    internal OrganicDocumentCreationStore(IDataProtectionProvider protectionProvider,
        ILogger<OrganicDocumentCreationStore> logger, string storageDirectory) : this(protectionProvider, logger)
    {
        directory = Path.GetFullPath(storageDirectory);
    }

    internal bool IsTypedWorkbookRequest(OrganicWireEnvelope envelope)
    {
        try
        {
            return string.Equals(envelope.CapabilityKey, Capability, StringComparison.OrdinalIgnoreCase) &&
                envelope.Properties is not null && envelope.Properties.TryGetValue("Parameters", out var parameters) &&
                parameters.ValueKind == JsonValueKind.Object && parameters.TryGetProperty("workbook", out _);
        }
        catch (Exception exception)
        {
            logger.LogWarning("Could not identify a typed workbook request ({ErrorType}).", exception.GetType().Name);
            throw;
        }
    }

    internal CompletedCreation? Claim(OrganicWireEnvelope envelope, Guid requestedSessionId, PublisherDocumentCreateRequest request)
    {
        if (envelope.MessageId == Guid.Empty || envelope.CorrelationId == Guid.Empty ||
            string.IsNullOrWhiteSpace(envelope.SourcePeerId))
            throw new ArgumentException("Document creation requires a complete authenticated request identity.");

        var claim = new Entry(envelope.MessageId, envelope.CorrelationId, envelope.SourcePeerId, requestedSessionId,
            Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(request))), null);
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

        var receipt = existing.Receipt ?? throw new InvalidOperationException(
            "The exact document creation was already started and its outcome is unconfirmed. Check the original publication before attempting another creation.");
        VerifyWorkbookBytes(receipt.Workbook, existing.WorkbookBytes);
        return new CompletedCreation(receipt, existing.WorkbookBytes, existing.WorkbookTitle, existing.WorkbookMessage);
    }

    internal Receipt Complete(OrganicWireEnvelope envelope, Guid requestedSessionId, PublisherDocumentCreateResult result)
    {
        try
        {
            if (!result.Success || result.SessionId == Guid.Empty || result.PublicationId == Guid.Empty ||
                result.PageId == Guid.Empty || result.ObjectId == Guid.Empty ||
                (requestedSessionId != Guid.Empty && requestedSessionId != result.SessionId))
                throw new InvalidOperationException("The editor did not confirm the exact document creation identities.");

            var entry = Read(envelope.MessageId);
            if (entry is null || entry.Receipt is not null || entry.CorrelationId != envelope.CorrelationId ||
                entry.RequestedSessionId != requestedSessionId || !string.Equals(entry.PeerId, envelope.SourcePeerId, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Document creation could not resolve its original claim.");

            var workbookBytes = result.Workbook is not null ? result.DocumentBytes : null;
            VerifyWorkbookBytes(result.Workbook, workbookBytes);
            var receipt = new Receipt(entry.RequestMessageId, entry.CorrelationId, entry.PeerId, entry.RequestedSessionId,
                result.SessionId, result.PublicationId, result.PageId, result.ObjectId, result.Kind, result.Page, result.Presentation, result.Workbook);
            Write(entry with
            {
                Receipt = receipt,
                WorkbookBytes = workbookBytes,
                WorkbookTitle = workbookBytes is null ? null : result.Title,
                WorkbookMessage = workbookBytes is null ? null : result.Message
            }, overwrite: true);
            return receipt;
        }
        catch (Exception exception)
        {
            logger.LogWarning("Could not confirm document creation request {RequestMessageId}: {ErrorType}.",
                envelope.MessageId, exception.GetType().Name);
            throw;
        }
    }

    internal Dictionary<string, JsonElement>? GetStatusProperties(string peerId, Guid messageId, Guid correlationId,
        Guid requestedSessionId, bool authenticated, OrganicFileTransferStore transfers, JsonSerializerOptions json)
    {
        try
        {
            var entry = Read(messageId);
            if (entry?.Receipt is not { } receipt || entry.CorrelationId != correlationId ||
                entry.RequestedSessionId != requestedSessionId || !string.Equals(entry.PeerId, peerId, StringComparison.OrdinalIgnoreCase) ||
                (receipt.Workbook is not null && !authenticated))
                return null;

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
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] PublisherWorkbookVerification? Workbook = null);

    internal sealed record CompletedCreation(Receipt Receipt, byte[]? WorkbookBytes, string? Title, string? Message);

    private sealed record Entry(Guid RequestMessageId, Guid CorrelationId, string PeerId, Guid RequestedSessionId,
        string RequestDigest, Receipt? Receipt,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] byte[]? WorkbookBytes = null,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? WorkbookTitle = null,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? WorkbookMessage = null);
}
