namespace PublisherStudio.BusinessObjects;

/// <summary>Native StoryEditor review states for a linked text proposal.</summary>
public enum OrganicStoryProposalStatus
{
    /// <summary>Available for the user to review.</summary>
    Pending,
    /// <summary>Claimed before modifying the live draft. An interrupted edit requires inspection.</summary>
    Applying,
    /// <summary>The user inserted or replaced text in the live StoryEditor draft.</summary>
    Applied,
    /// <summary>The user revised the proposed text and inserted it into the live draft.</summary>
    Corrected,
    /// <summary>The user dismissed the proposal.</summary>
    Declined
}

/// <summary>PublisherStudio-owned evidence for an authenticated request and its StoryEditor outcome.</summary>
/// <param name="RequestMessageId">Original authenticated 1-Wire message identifier.</param>
/// <param name="CorrelationId">Original 1-Wire correlation identifier.</param>
/// <param name="PeerId">Authenticated requester.</param>
/// <param name="Target">Exact proposal target supplied with the request.</param>
/// <param name="StoryId">Native story identifier addressed by the target.</param>
/// <param name="Status">Latest native review state.</param>
/// <param name="UpdatedUtc">Timestamp of the persisted state transition.</param>
public sealed record OrganicStoryProposalReceipt(Guid RequestMessageId, Guid CorrelationId, string PeerId,
    string Target, Guid StoryId, OrganicStoryProposalStatus Status, DateTimeOffset UpdatedUtc)
{
    /// <summary>Checks the origin and exact destination of the same native request.</summary>
    /// <param name="peerId">Authenticated request origin.</param>
    /// <param name="correlationId">Original request correlation identifier.</param>
    /// <param name="target">Original exact target.</param>
    /// <returns>True when the three values match the persisted receipt.</returns>
    public bool Matches(string peerId, Guid correlationId, string target)
        => CorrelationId == correlationId
           && string.Equals(PeerId, peerId, StringComparison.OrdinalIgnoreCase)
           && string.Equals(Target, target, StringComparison.Ordinal);
}
