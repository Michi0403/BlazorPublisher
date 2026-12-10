using System.Buffers.Binary;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using LocalGPT.WireProtocol;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using PublisherStudio.BusinessObjects;
using PublisherStudio.Services;
using PublisherStudio.Services.OrganicPlugins;

internal static class TrainedImageDelivery
{
    private const string Png = "iVBORw0KGgoAAAANSUhEUgAAAAIAAAACCAIAAAD91JpzAAAAEElEQVR4nGP4z8DAAMJgAgAZ9AL+q0FWvAAAAABJRU5ErkJggg==";
    private const string Mime = "image/png";

    private sealed record ExactInput(string Sha256, PublisherMediaGraftProvenance Graft);

    internal static async Task<int> RunAsync(IServiceProvider services, string directory, bool replay)
    {
        var path = Path.Combine(directory, "trained-image.pubstudio.json");
        var state = services.GetRequiredService<EditorStateService>();
        var files = services.GetRequiredService<PublicationFileService>();
        var peer = DispatchProxy.Create<ILocalGptConnectionService, ChunkPeer>();
        var fixture = (ChunkPeer)(object)peer;
        var download = new PublisherGeneratedMediaService(peer, services.GetRequiredService<IOrganicPluginProtocolCodec>(),
            services.GetRequiredService<IOptions<OrganicPluginOptions>>(), NullLogger<PublisherGeneratedMediaService>.Instance);
        var runId = Guid.Parse("484ceb2f-94d2-48dd-a983-a448965d00de");
        var graft = new PublisherMediaGraftProvenance(Guid.Parse("02d2112c-fff1-440e-adcf-63115070a74f"), new string('A', 64), new string('B', 64));
        var exactPath = Path.Combine(directory, "trained-image-input.json");
        var exact = File.Exists(exactPath) ? JsonSerializer.Deserialize<ExactInput>(await File.ReadAllTextAsync(exactPath)) : null;
        fixture.Source = exact is null ? Convert.FromBase64String(Png) : await File.ReadAllBytesAsync(Path.Combine(directory, "trained-image-input.png"));
        var fileDigest = Convert.ToHexString(SHA256.HashData(fixture.Source));
        if (exact is not null)
        {
            Check(fileDigest == exact.Sha256, "The supplied trained PNG must match its recorded artifact hash.");
            graft = exact.Graft;
        }
        var pixelWidth = BinaryPrimitives.ReadInt32BigEndian(fixture.Source.AsSpan(16, 4));
        var pixelHeight = BinaryPrimitives.ReadInt32BigEndian(fixture.Source.AsSpan(20, 4));
        fixture.ContentType = Mime;

        if (!replay)
        {
            var legacy = await download.DownloadAsync(ChunkPeer.PeerId, Guid.NewGuid(), "picture", default);
            Check(legacy is { Graft: null, PeerChecksumVerified: false } && legacy.Sha256 == fileDigest,
                "Legacy media without a peer digest is unchanged.");

            fixture.Digest = fileDigest;
            fixture.GraftForOffset = _ => graft;
            await Reject("unsigned trained image", () => download.DownloadAsync(ChunkPeer.PeerId, runId, "picture", default));
            fixture.SecurityForOffset = offset => offset == 0 ? OneWireSecurityMode.EncryptedAndSigned : OneWireSecurityMode.None;
            await Reject("unsigned later trained chunk", () => download.DownloadAsync(ChunkPeer.PeerId, runId, "picture", default));
            fixture.SecurityForOffset = _ => OneWireSecurityMode.EncryptedAndSigned;
            foreach (var badDigest in new[] { string.Empty, new string('Z', 64), new string('F', 64) })
            {
                fixture.Digest = badDigest;
                await Reject("missing, invalid or mismatched file digest", () => download.DownloadAsync(ChunkPeer.PeerId, runId, "picture", default));
            }
            fixture.Digest = fileDigest;
            foreach (var invalid in new[]
            {
                graft with { DeploymentId = Guid.Empty },
                graft with { CheckpointSha256 = new string('x', 64) },
                graft with { AdapterSha256 = "short" }
            })
            {
                fixture.GraftForOffset = _ => invalid;
                await Reject("invalid trained deployment or digest", () => download.DownloadAsync(ChunkPeer.PeerId, runId, "picture", default));
            }
            foreach (var different in new[]
            {
                graft with { DeploymentId = Guid.NewGuid() },
                graft with { CheckpointSha256 = new string('C', 64) },
                graft with { AdapterSha256 = new string('D', 64) },
                null
            })
            {
                fixture.GraftForOffset = offset => offset == 0 ? graft : different;
                await Reject("changed or removed trained binding", () => download.DownloadAsync(ChunkPeer.PeerId, runId, "picture", default));
            }
            fixture.GraftForOffset = offset => offset == 0 ? null : graft;
            await Reject("trained binding introduced during a legacy transfer", () => download.DownloadAsync(ChunkPeer.PeerId, runId, "picture", default));
            fixture.ContentType = "audio/wav";
            fixture.GraftForOffset = _ => graft;
            await Reject("trained image provenance on audio", () => download.DownloadAsync(ChunkPeer.PeerId, runId, "audio", default));
            fixture.ContentType = Mime;
        }
        else
        {
            state.Load(await File.ReadAllTextAsync(path));
        }

        fixture.Digest = fileDigest;
        fixture.SecurityForOffset = _ => OneWireSecurityMode.EncryptedAndSigned;
        fixture.GraftForOffset = offset => offset == 0 ? graft with { AdapterSha256 = graft.AdapterSha256.ToLowerInvariant() } : graft;
        var received = await download.DownloadAsync(ChunkPeer.PeerId, runId, "picture", default);
        Check(received is { PeerChecksumVerified: true } && received.Graft == graft && received.Bytes.SequenceEqual(fixture.Source),
            "Protected chunks preserve one trained identity and exact PNG bytes.");
        var receipt = new PublisherMediaInsertionReceipt(received!.DeliveryId, state.Document.Id, state.CurrentPage.Id,
            Guid.Empty, Mime, received.Bytes.Length, fileDigest, true) { Graft = received.Graft };
        var dataUrl = $"data:{Mime};base64,{Convert.ToBase64String(received.Bytes)}";
        if (!replay)
        {
            var image = state.AddImage(dataUrl, "Trained image fixture", pixelWidth: pixelWidth, pixelHeight: pixelHeight, delivery: receipt);
            Check(state.Document.GeneratedMediaInsertions?.Single().Graft == graft &&
                state.FindGeneratedMedia<ImageFrameElement>(receipt)?.Id == image.Id, "Native insertion stores the trained binding.");
            await File.WriteAllTextAsync(path, files.Serialize(state.Document));
            Console.WriteLine($"PASS protected trained PNG chunks, legacy media, file digest and provenance negative controls, native save and file SHA-256 {fileDigest}");
            return 0;
        }

        var saved = state.Document.GeneratedMediaInsertions?.Single() ?? throw new InvalidOperationException("The trained image receipt was not saved.");
        var reopened = state.AddImage(dataUrl, "Trained image fixture", delivery: receipt);
        Check(saved.Graft == graft && saved.ElementId == reopened.Id && reopened.OriginalDataUrl == dataUrl &&
            state.CurrentPage.Elements.OfType<ImageFrameElement>().Count() == 1, "A new process reopens the trained binding, bytes and original object without duplicate insertion.");
        foreach (var different in new[]
        {
            receipt with { Graft = graft with { DeploymentId = Guid.NewGuid() } },
            receipt with { Graft = graft with { CheckpointSha256 = new string('C', 64) } },
            receipt with { Graft = graft with { AdapterSha256 = new string('D', 64) } },
            receipt with { Graft = null },
            receipt with { PeerChecksumVerified = false }
        })
            RejectReplay(() => state.AddImage(dataUrl, "Conflicting trained image fixture", delivery: different));
        reopened.OriginalDataUrl = $"data:{Mime};base64,AAAA";
        RejectReplay(() => state.AddImage(dataUrl, "Changed trained image fixture", delivery: receipt));
        Console.WriteLine("PASS trained receipt and PNG reopen in a fresh process, exact replay, attribute conflicts, and changed native bytes");
        return 0;
    }

    private static async Task Reject(string scenario, Func<Task<PublisherGeneratedMedia?>> operation)
    {
        try { await operation(); }
        catch (InvalidDataException) { return; }
        throw new Exception($"The receiver accepted {scenario}.");
    }

    private static void RejectReplay(Action operation)
    {
        try { operation(); }
        catch (InvalidOperationException) { return; }
        throw new Exception("A conflicting trained image replay was accepted.");
    }

    private static void Check(bool success, string stage)
    {
        if (!success) throw new InvalidOperationException(stage);
    }
}
