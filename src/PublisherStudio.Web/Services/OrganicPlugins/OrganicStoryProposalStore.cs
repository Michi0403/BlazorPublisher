using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using PublisherStudio.BusinessObjects;

namespace PublisherStudio.Services.OrganicPlugins;

/// <summary>Owns protected StoryEditor proposals and their native review receipts.</summary>
/// <param name="protectionProvider">PublisherStudio's persistent application data protection provider.</param>
/// <param name="logger">Receives storage diagnostics without proposal text.</param>
public sealed class OrganicStoryProposalStore(IDataProtectionProvider protectionProvider, ILogger<OrganicStoryProposalStore> logger)
{
    private readonly string directory = PublisherApplicationDataPaths.ResolveUserPath("OrganicPlugins", "StoryProposals");
    private readonly IDataProtector protector = protectionProvider.CreateProtector("PublisherStudio.OrganicStoryProposals.v1");
    private readonly object gate = new();
    private readonly HashSet<Guid> activeApplications = [];

    internal OrganicStoryProposalStore(IDataProtectionProvider protectionProvider,
        ILogger<OrganicStoryProposalStore> logger, string storageDirectory) : this(protectionProvider, logger)
    {
        directory = Path.GetFullPath(storageDirectory);
    }

    /// <summary>Records a StoryEditor proposal or returns the receipt for the same already recorded request.</summary>
    /// <param name="request">Authenticated request delivered by the organic work executor.</param>
    /// <param name="proposal">Validated proposal text and exact destination.</param>
    /// <returns>The native receipt, or null for a legacy target outside StoryEditor.</returns>
    public OrganicStoryProposalReceipt? Record(OrganicWireEnvelope request, OrganicTextInsertionProposal proposal)
    {
        try
        {
            var segments = proposal.Target.Split(':', 3);
            if (!proposal.Target.StartsWith("StoryEditor:", StringComparison.OrdinalIgnoreCase))
                return null;
            if (segments.Length != 3 || !Guid.TryParseExact(segments[1], "D", out var storyId) || storyId == Guid.Empty
                || string.IsNullOrWhiteSpace(segments[2]) || request.MessageId == Guid.Empty || request.CorrelationId == Guid.Empty
                || string.IsNullOrWhiteSpace(request.SourcePeerId))
                throw new ArgumentException("A StoryEditor proposal requires a valid story target and authenticated request.");

            lock (gate)
            {
                var existing = Read(request.MessageId);
                if (existing is not null)
                {
                    if (existing.Receipt.Matches(request.SourcePeerId, request.CorrelationId, proposal.Target))
                        return existing.Receipt;
                    throw new InvalidOperationException("The StoryEditor proposal identifier is already bound to a different request.");
                }
                var receipt = new OrganicStoryProposalReceipt(request.MessageId, request.CorrelationId,
                    request.SourcePeerId, proposal.Target, storyId, OrganicStoryProposalStatus.Pending, DateTimeOffset.UtcNow);
                proposal.Id = request.MessageId;
                Save(new StoredProposal(receipt, proposal), overwrite: false);
                return receipt;
            }
        }
        catch (Exception exception)
        {
            logger.LogError("Could not record a StoryEditor proposal: {ErrorType}.", exception.GetType().Name);
            throw;
        }
    }

    /// <summary>Lists durable proposals that the user can still review.</summary>
    /// <returns>Pending proposal content.</returns>
    public IReadOnlyList<OrganicTextInsertionProposal> GetPending()
    {
        try
        {
            lock (gate)
                return ReadAll().Where(entry => entry.Receipt.Status == OrganicStoryProposalStatus.Pending)
                    .Select(entry => entry.Proposal).OfType<OrganicTextInsertionProposal>().ToArray();
        }
        catch (Exception exception)
        {
            logger.LogError("Could not list pending a StoryEditor proposal: {ErrorType}.", exception.GetType().Name);
            throw;
        }
    }

    /// <summary>Lists claimed edits that require inspection before the proposal is resolved.</summary>
    /// <param name="storyId">Current native story.</param>
    /// <returns>Receipts for the current story's interrupted or in-progress edit.</returns>
    public IReadOnlyList<OrganicStoryProposalReceipt> GetApplying(Guid storyId)
    {
        try
        {
            lock (gate)
                return ReadAll().Select(entry => entry.Receipt).Where(receipt => receipt.StoryId == storyId
                    && receipt.Status == OrganicStoryProposalStatus.Applying
                    && !activeApplications.Contains(receipt.RequestMessageId)).ToArray();
        }
        catch (Exception exception)
        {
            logger.LogError("Could not list interrupted a StoryEditor proposal: {ErrorType}.", exception.GetType().Name);
            throw;
        }
    }

    /// <summary>Checks whether the exact target already has a durable proposal.</summary>
    /// <param name="target">Exact StoryEditor proposal target.</param>
    /// <returns>Whether a pending or resolved proposal is present.</returns>
    public bool HasTarget(string target)
    {
        try
        {
            lock (gate)
                return ReadAll().Any(entry => string.Equals(entry.Receipt.Target, target, StringComparison.Ordinal));
        }
        catch (Exception exception)
        {
            logger.LogError("Could not check for a StoryEditor proposal: {ErrorType}.", exception.GetType().Name);
            throw;
        }
    }

    /// <summary>Reads a receipt only for its authenticated requester and original target.</summary>
    /// <param name="peerId">Authenticated requester asking for its result.</param>
    /// <param name="messageId">Original request message identifier.</param>
    /// <param name="correlationId">Original request correlation identifier.</param>
    /// <param name="target">Exact target of the request.</param>
    /// <returns>The matching native receipt or null.</returns>
    public OrganicStoryProposalReceipt? Get(string peerId, Guid messageId, Guid correlationId, string target)
    {
        try
        {
            lock (gate)
            {
                var receipt = Read(messageId)?.Receipt;
                return receipt is not null && receipt.Matches(peerId, correlationId, target) ? receipt : null;
            }
        }
        catch (Exception exception)
        {
            logger.LogError("Could not look up a StoryEditor proposal: {ErrorType}.", exception.GetType().Name);
            throw;
        }
    }

    /// <summary>Transitions a proposal only from the expected state and in its owning story.</summary>
    /// <param name="id">Proposal identifier from the review panel.</param>
    /// <param name="storyId">Native story displaying the proposal.</param>
    /// <param name="from">Required previous state.</param>
    /// <param name="to">Requested native outcome.</param>
    /// <param name="recovering">Whether the user is resolving an interrupted draft edit.</param>
    /// <returns>True on a transition, false for a stale or wrong story, null for a legacy proposal.</returns>
    public bool? TryTransition(Guid id, Guid storyId, OrganicStoryProposalStatus from, OrganicStoryProposalStatus to, bool recovering = false)
    {
        try
        {
            if ((from, to) is not ((OrganicStoryProposalStatus.Pending, OrganicStoryProposalStatus.Applying)
                or (OrganicStoryProposalStatus.Pending, OrganicStoryProposalStatus.Declined)
                or (OrganicStoryProposalStatus.Applying, OrganicStoryProposalStatus.Applied)
                or (OrganicStoryProposalStatus.Applying, OrganicStoryProposalStatus.Corrected)
                or (OrganicStoryProposalStatus.Applying, OrganicStoryProposalStatus.Declined)))
                throw new ArgumentException("Invalid StoryEditor proposal transition.");

            lock (gate)
            {
                var entry = Read(id);
                if (entry is null)
                    return null;
                if (entry.Receipt.StoryId != storyId || entry.Receipt.Status != from ||
                    (from == OrganicStoryProposalStatus.Applying && recovering == activeApplications.Contains(id)))
                    return false;
                var receipt = entry.Receipt with { Status = to, UpdatedUtc = DateTimeOffset.UtcNow };
                Save(new StoredProposal(receipt, to == OrganicStoryProposalStatus.Applying ? entry.Proposal : null), overwrite: true);
                if (to == OrganicStoryProposalStatus.Applying)
                    activeApplications.Add(id);
                else
                    activeApplications.Remove(id);
                return true;
            }
        }
        catch (Exception exception)
        {
            logger.LogError("Could not transition a StoryEditor proposal: {ErrorType}.", exception.GetType().Name);
            throw;
        }
    }

    /// <summary>Releases a failed or abandoned application for explicit native inspection.</summary>
    /// <param name="id">Claim held by the live StoryEditor workflow.</param>
    public void ReleaseApplication(Guid id)
    {
        try
        {
            lock (gate)
                activeApplications.Remove(id);
        }
        catch (Exception exception)
        {
            logger.LogError("Could not release an in-progress claim for a StoryEditor proposal: {ErrorType}.", exception.GetType().Name);
            throw;
        }
    }

    private List<StoredProposal> ReadAll()
    {
        var proposals = new List<StoredProposal>();
        try
        {
            if (!Directory.Exists(directory))
                return proposals;

            foreach (var file in Directory.EnumerateFiles(directory, "*.receipt"))
            {
                if (!Guid.TryParseExact(Path.GetFileNameWithoutExtension(file), "N", out var id))
                    continue;

                try
                {
                    if (Read(id) is { } entry)
                        proposals.Add(entry);
                }
                catch (Exception exception) when (exception is IOException or InvalidDataException or CryptographicException or JsonException)
                {
                    logger.LogWarning("Could not read persisted StoryEditor proposal {MessageId}: {ErrorType}.", id, exception.GetType().Name);
                }
            }
            return proposals;
        }
        catch (Exception exception)
        {
            logger.LogError("Could not enumerate StoryEditor proposals: {ErrorType}.", exception.GetType().Name);
            throw;
        }
    }

    private StoredProposal? Read(Guid id)
    {
        try
        {
            var file = Path.Combine(directory, $"{id:N}.receipt");
            byte[] data;
            try { data = File.ReadAllBytes(file); }
            catch (FileNotFoundException) { return null; }
            catch (DirectoryNotFoundException) { return null; }
            var entry = JsonSerializer.Deserialize<StoredProposal>(protector.Unprotect(data));
            if (entry?.Receipt?.RequestMessageId != id)
                throw new InvalidDataException("The persisted proposal does not match its request identifier.");
            return entry;
        }
        catch (Exception exception)
        {
            logger.LogError("Could not read a StoryEditor proposal: {ErrorType}.", exception.GetType().Name);
            throw;
        }
    }

    private void Save(StoredProposal entry, bool overwrite)
    {
        try
        {
            Directory.CreateDirectory(directory);
            var file = Path.Combine(directory, $"{entry.Receipt.RequestMessageId:N}.receipt");
            var temp = Path.Combine(directory, $"{Guid.NewGuid():N}.tmp");
            var data = protector.Protect(JsonSerializer.SerializeToUtf8Bytes(entry));
            try
            {
                using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    stream.Write(data);
                    stream.Flush(flushToDisk: true);
                }
                File.Move(temp, file, overwrite);
            }
            finally
            {
                try
                {
                    File.Delete(temp);
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    logger.LogWarning("Could not remove a temporary StoryEditor proposal receipt: {ErrorType}.", exception.GetType().Name);
                }
            }
        }
        catch (Exception exception)
        {
            logger.LogError("Could not save a StoryEditor proposal: {ErrorType}.", exception.GetType().Name);
            throw;
        }
    }

    private sealed record StoredProposal(OrganicStoryProposalReceipt Receipt, OrganicTextInsertionProposal? Proposal);
}
