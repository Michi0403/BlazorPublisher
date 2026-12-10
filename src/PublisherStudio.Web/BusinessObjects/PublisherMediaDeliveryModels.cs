using System.Text.Json.Serialization;

namespace PublisherStudio.BusinessObjects;

/// <summary>Verified bytes and file information for one generated publication asset.</summary>
public sealed record PublisherGeneratedMedia(string FileName, string ContentType, byte[] Bytes)
{
    /// <summary>Stable peer-scoped delivery identity for replay detection in the receiving publication.</summary>
    public Guid DeliveryId { get; init; }
    /// <summary>SHA-256 of the bytes actually received by this editor.</summary>
    public string Sha256 { get; init; } = string.Empty;
    /// <summary>Indicates that the peer supplied a digest and the received bytes matched it.</summary>
    public bool PeerChecksumVerified { get; init; }
    /// <summary>Verified provenance supplied for a GRAFT trained image.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public PublisherMediaGraftProvenance? Graft { get; init; }
}

/// <summary>Identifies the native object created for a received media request and the transferred source bytes.</summary>
public sealed record PublisherMediaInsertionReceipt(Guid DeliveryId, Guid PublicationId, Guid PageId, Guid ElementId,
    string ContentType, long ByteLength, string Sha256, bool PeerChecksumVerified)
{
    /// <summary>Source picture or video frame dimensions observed by the receiving browser decoder.</summary>
    public PictureImageSize? ImageSize { get; init; }
    /// <summary>Playback duration observed on the received audio or video.</summary>
    public double? DurationSeconds { get; init; }
    /// <summary>Verified training deployment for the saved original image, when supplied.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public PublisherMediaGraftProvenance? Graft { get; init; }
}

/// <summary>Binds a delivered GRAFT image to its trained deployment, checkpoint and adapter.</summary>
public sealed record PublisherMediaGraftProvenance(Guid DeploymentId, string CheckpointSha256, string AdapterSha256);

/// <summary>Natural pixel dimensions of an image decoded by the browser.</summary>
public sealed class PictureImageSize
{
    /// <summary>Width in pixels.</summary>
    public int Width { get; set; }
    /// <summary>Height in pixels.</summary>
    public int Height { get; set; }
}

/// <summary>Authenticated reply containing one chunk of a generated LocalGPT asset.</summary>
internal sealed record PublisherMediaReadResult(string Status, string ArtifactId, string FileName,
    string ContentType, long Length, long Offset, byte[]? Data, string? Sha256 = null,
    PublisherMediaGraftProvenance? Graft = null);
