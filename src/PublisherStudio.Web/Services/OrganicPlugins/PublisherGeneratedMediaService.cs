using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using PublisherStudio.BusinessObjects;

namespace PublisherStudio.Services.OrganicPlugins;

/// <summary>Reads approved generated media through the existing paired 1-Wire connection.</summary>
public sealed class PublisherGeneratedMediaService(ILocalGptConnectionService localGpt, IOrganicPluginProtocolCodec codec,
    IOptions<OrganicPluginOptions> options, ILogger<PublisherGeneratedMediaService> logger)
{
    internal const string CapabilityKey = "localgpt.media.delivery.read";

    /// <summary>Returns validated media bytes, or null while LocalGPT is still waiting for a successful generation.</summary>
    public async Task<PublisherGeneratedMedia?> DownloadAsync(string peerId, Guid councilCorrelationId, string kind, CancellationToken cancellationToken)
    {
        try
        {
        var expectedType = kind switch
        {
            "picture" => "image/png",
            "video" => "video/mp4",
            "audio" => "audio/wav",
            _ => throw new ArgumentException("Unsupported generated media kind.", nameof(kind))
        };
        var configuredFrameSize = Math.Min(options.Value.MaximumMessageBytes, OrganicWireProtocol.MaximumMessageBytes);
        var chunkSize = (configuredFrameSize - 2048) / 4;
        if (chunkSize <= 0) throw new InvalidOperationException("The configured 1-Wire message size is too small for media delivery.");

        string artifactId = string.Empty;
        string fileName = string.Empty;
        string? expectedDigest = null;
        PublisherMediaGraftProvenance? expectedGraft = null;
        long length = 0;
        using var stream = new MemoryStream();
        do
        {
            if (!localGpt.State.IsLinked || !string.Equals(peerId, localGpt.State.PeerId, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Reconnect the LocalGPT peer that started this media request.");
            var requestId = await localGpt.SendEnvelopeAsync(new OrganicWireEnvelope
            {
                MessageType = OrganicWireMessageType.Invoke,
                CapabilityKey = CapabilityKey,
                TargetPeerId = peerId,
                Controller = "OneWire",
                Method = "GET",
                Route = "/api/onewire/http-json",
                Properties = new Dictionary<string, JsonElement>
                {
                    ["Parameters"] = JsonSerializer.SerializeToElement(new
                    {
                        CouncilCorrelationId = councilCorrelationId, ArtifactId = artifactId,
                        Offset = stream.Length, Count = chunkSize
                    }, codec.JsonOptions)
                }
            }, cancellationToken).ConfigureAwait(false);
            var response = await localGpt.WaitForResultAsync(requestId, TimeSpan.FromSeconds(30), cancellationToken).ConfigureAwait(false);
            if (response.MessageType == OrganicWireMessageType.ApprovalRequired)
                throw new InvalidOperationException("LocalGPT requested approval for the media transfer. Its peer-scoped media delivery capability must be available before retrying.");
            if (response.MessageType == OrganicWireMessageType.Error)
                throw new InvalidOperationException(string.IsNullOrWhiteSpace(response.Error) ? "LocalGPT could not return the generated media." : response.Error);
            if (response.MessageType != OrganicWireMessageType.WorkResult || !string.Equals(response.SourcePeerId, peerId, StringComparison.OrdinalIgnoreCase) ||
                response.CapabilityKey != CapabilityKey || response.Properties is null ||
                !response.Properties.TryGetValue("Media", out var payload) ||
                payload.Deserialize<PublisherMediaReadResult>(codec.JsonOptions) is not { } chunk)
                throw new InvalidDataException("LocalGPT returned an invalid generated media receipt.");
            if (chunk.Status == "Waiting" && stream.Length == 0) return null;
            if (chunk.Status == "CompletedWithoutFile" && stream.Length == 0)
                throw new InvalidOperationException("The LocalGPT Council ended without a generated file. Open the Council in LocalGPT Chat to see what blocked generation.");
            if (chunk.Status == "Unavailable") throw new InvalidOperationException("The generated media request has expired or is unavailable.");
            if (chunk.Status != "Ready" || chunk.ContentType != expectedType || chunk.Offset != stream.Length ||
                chunk.Length <= 0 || chunk.Length > options.Value.MaximumGeneratedMediaBytes ||
                chunk.Data is not { Length: > 0 } data || data.Length > chunkSize || data.Length > chunk.Length - stream.Length ||
                string.IsNullOrWhiteSpace(chunk.ArtifactId) || string.IsNullOrWhiteSpace(chunk.FileName))
                throw new InvalidDataException("LocalGPT returned an incompatible or oversized media artifact.");

            var graft = chunk.Graft;
            if (graft is not null)
            {
                if (kind is not ("picture" or "video") || response.SecurityMode is not (OneWireSecurityMode.Signed or OneWireSecurityMode.EncryptedAndSigned) ||
                    graft.DeploymentId == Guid.Empty || !IsSha256(graft.CheckpointSha256) || !IsSha256(graft.AdapterSha256) || !IsSha256(chunk.Sha256))
                    throw new InvalidDataException("GRAFT media delivery requires a protected response, an exact deployment, and valid checkpoint, adapter and file SHA-256 digests.");
                graft = graft with
                {
                    CheckpointSha256 = graft.CheckpointSha256.ToUpperInvariant(),
                    AdapterSha256 = graft.AdapterSha256.ToUpperInvariant()
                };
            }

            if (stream.Length == 0)
            {
                artifactId = chunk.ArtifactId;
                fileName = Path.GetFileName(chunk.FileName);
                length = chunk.Length;
                expectedDigest = string.IsNullOrEmpty(chunk.Sha256) ? null : chunk.Sha256;
                expectedGraft = graft;
            }
            else if (artifactId != chunk.ArtifactId || length != chunk.Length || fileName != chunk.FileName ||
                !string.Equals(expectedDigest ?? string.Empty, chunk.Sha256 ?? string.Empty, StringComparison.OrdinalIgnoreCase) || expectedGraft != graft)
                throw new InvalidDataException("The generated media artifact changed during transfer.");

            stream.Write(data);
        } while (stream.Length < length);

        var bytes = stream.ToArray();
        var digest = Convert.ToHexString(SHA256.HashData(bytes));
        if (expectedDigest is not null && !string.Equals(expectedDigest, digest, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("The generated media did not match the checksum published by LocalGPT.");

        var valid = kind switch
        {
            "picture" => bytes.AsSpan().StartsWith(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }),
            "video" => bytes.Length >= 12 && bytes.AsSpan(4, 4).SequenceEqual("ftyp"u8),
            "audio" => bytes.Length >= 12 && bytes.AsSpan().StartsWith("RIFF"u8) && bytes.AsSpan(8, 4).SequenceEqual("WAVE"u8),
            _ => false
        };
        if (!valid) throw new InvalidDataException("The generated media does not match its file format.");
        var deliveryKey = Encoding.UTF8.GetBytes($"{peerId.ToUpperInvariant()}:{councilCorrelationId:N}");
        return new(fileName, expectedType, bytes)
        {
            DeliveryId = new Guid(SHA256.HashData(deliveryKey).AsSpan(0, 16)),
            Sha256 = digest,
            PeerChecksumVerified = expectedDigest is not null,
            Graft = expectedGraft
        };

        static bool IsSha256(string? value) => value is { Length: 64 } && value.All(char.IsAsciiHexDigit);
        }
        catch (OperationCanceledException error) when (cancellationToken.IsCancellationRequested)
        {
            logger.LogDebug(error, "Canceled retrieval of generated media for Council {CouncilCorrelationId}.", councilCorrelationId);
            throw;
        }
        catch (Exception error)
        {
            logger.LogWarning(error, "Could not retrieve generated media for Council {CouncilCorrelationId}.", councilCorrelationId);
            throw;
        }
    }
}
