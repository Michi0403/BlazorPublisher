using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using LocalGPT.WireProtocol;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using PublisherStudio.BusinessObjects;
using PublisherStudio.Services;
using PublisherStudio.Services.OrganicPlugins;

internal static partial class TrainedWireDelivery
{
    private const string Mime = "video/mp4";
    private const double Duration = 9d / 4;

    internal static async Task<int> RunAsync(IServiceProvider services, string directory, bool replay, bool storyStatus, bool workbookOrder)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var token = timeout.Token;
        var exchange = new Exchange(Path.Combine(directory, replay ? "replay" : "create"), token);
        var security = services.GetRequiredService<IOrganicRuntimeSecurityService>();
        var status = await security.GetStatusAsync();
        var profile = Path.Combine(directory, "profile") + Path.DirectorySeparatorChar;
        Check(status.HasSecret == replay && Path.GetFullPath(status.SecretPath).StartsWith(profile, StringComparison.Ordinal),
            "An isolated PublisherStudio identity is required.");
        var localPeer = $"publisherstudio:{Environment.MachineName}";
        if (!replay)
        {
            var ticket = await security.CreatePairingTicketAsync(TimeSpan.FromMinutes(5));
            await exchange.SendAsync("receiver.ticket", JsonSerializer.Serialize(ticket));
            var remote = JsonSerializer.Deserialize<OneWirePairingTicket>(await exchange.ReceiveAsync("sender.ticket"))!;
            var file = JsonNode.Parse(await File.ReadAllTextAsync(status.SecretPath, token))!;
            var seed = Convert.FromBase64String(file["MfaSeed"]!.GetValue<string>());
            try
            {
                Check(remote.PeerId == "localgpt" && await security.EstablishTrustAsync(new OneWireTrustEstablishmentRequest
                {
                    Ticket = remote, MfaCode = SavedTrustRenewal.Totp(seed), ValidForMinutes = 5
                }), "Fixture pairing failed.");
            }
            finally { CryptographicOperations.ZeroMemory(seed); }
        }
        Check((await security.GetTrustedPeersAsync()).Single().PeerId == "localgpt", "Wrong fixture peer.");
        if (workbookOrder)
        {
            try { await SendWorkbookOrderAsync(services, exchange, security, localPeer, token); }
            finally { Check(await security.RevokeTrustAsync("localgpt"), "Workbook fixture trust cleanup failed."); }
            Console.WriteLine("PASS signed editor requests for conflicting and consistent orders, no document creation.");
            return 0;
        }
        if (storyStatus)
        {
            await VerifyStoryStatusAsync(services, exchange, security, localPeer, token);
            if (replay) Check(await security.RevokeTrustAsync("localgpt"), "Fixture trust cleanup failed.");
            Console.WriteLine($"PASS GRAFT Story receiver replay={replay}, signed status and ownership controls.");
            return 0;
        }
        var state = services.GetRequiredService<EditorStateService>();
        var files = services.GetRequiredService<PublicationFileService>();
        var path = Path.Combine(directory, "videos.pubstudio.json");
        if (replay) state.Load(await File.ReadAllTextAsync(path, token));

        var codec = services.GetRequiredService<IOrganicPluginProtocolCodec>();
        var peer = DispatchProxy.Create<ILocalGptConnectionService, VideoPeer>();
        var transport = (VideoPeer)(object)peer;
        var download = new PublisherGeneratedMediaService(peer, codec,
            Options.Create(new OrganicPluginOptions { MaximumMessageBytes = 2048 + 4 * 256 }),
            NullLogger<PublisherGeneratedMediaService>.Instance);
        var sequence = 0;
        var messages = new HashSet<Guid>();

        foreach (var (name, correlation, deployment, digest) in new[]
        {
            ("text-to-video", Guid.Parse("f64ef445-a7ea-4fc6-aca3-e28431742a20"),
                Guid.Parse("bd3140e7-adbd-406b-aa87-27349ecfccb5"), "7D94F0A12A61F97E8A41FBC450F1B431668D755194029CE70A8BB4FF76D8BF93"),
            ("image-to-video", Guid.Parse("ca707382-41cb-46f1-8c48-d273af0c45fa"),
                Guid.Parse("ea302174-d6ed-4216-ac07-896fdce4c91f"), "A881352041DCA01B52002868A15BDA908145F0D81833F5262B485533A050A225")
        })
        {
            var chunks = new List<JsonElement>();
            transport.ExchangeAsync = async request =>
            {
                request.SourcePeerId = localPeer;
                await security.ProtectOutgoingAsync(request, token);
                Check(request.SecurityMode == OneWireSecurityMode.EncryptedAndSigned && request.Properties is null,
                    "Unprotected request.");
                await exchange.SendAsync($"request-{sequence}", codec.Serialize(request));
                var frame = await exchange.ReceiveAsync($"reply-{sequence++}");
                var reply = codec.DeserializeAndValidate(frame);
                Check(reply.SecurityMode == OneWireSecurityMode.EncryptedAndSigned && reply.Properties is null &&
                    reply.SourcePeerId == "localgpt" && reply.TargetPeerId == localPeer && messages.Add(reply.MessageId) &&
                    reply.CorrelationId == request.CorrelationId && reply.ReplyToMessageId == request.MessageId,
                    "Inconsistent response envelope.");
                if (chunks.Count == 0)
                {
                    var changed = codec.DeserializeAndValidate(frame);
                    changed.ReplyToMessageId = Guid.NewGuid();
                    try
                    {
                        await security.UnprotectIncomingAsync(changed, token);
                        throw new InvalidOperationException("Accepted changed reply binding.");
                    }
                    catch (CryptographicException) { }
                }
                await security.UnprotectIncomingAsync(reply, token);
                chunks.Add(reply.Properties!["Media"]);
                return reply;
            };
            var received = await download.DownloadAsync("localgpt", correlation, "video", token)
                ?? throw new InvalidDataException("Expected a complete video.");
            var graft = received.Graft ?? throw new InvalidDataException("Missing trained identity.");
            Check(chunks.Count > 1 && received.PeerChecksumVerified && received.Sha256 == digest &&
                Convert.ToHexString(SHA256.HashData(received.Bytes)) == digest && graft.DeploymentId == deployment &&
                received.ContentType == Mime, "Unexpected trained video.");
            await RejectCorruptedChunksAsync(download, transport, correlation, chunks, token);

            var receipt = new PublisherMediaInsertionReceipt(received.DeliveryId, state.Document.Id, state.CurrentPage.Id,
                Guid.Empty, Mime, received.Bytes.Length, digest, true) { Graft = graft, DurationSeconds = Duration };
            var url = $"data:{Mime};base64,{Convert.ToBase64String(received.Bytes)}";
            if (replay)
            {
                var saved = state.Document.GeneratedMediaInsertions!.Single(item => item.DeliveryId == receipt.DeliveryId);
                Check(saved.Graft == graft && saved.DurationSeconds == Duration &&
                    state.FindGeneratedMedia<VideoElement>(receipt)?.Id == saved.ElementId, "Missing saved video binding.");
            }
            var video = state.AddVideo(url, Mime, name, Duration, delivery: receipt);
            Check(video.DataUrl == url && video.DurationSeconds == Duration && video.MimeType == Mime &&
                state.Document.GeneratedMediaInsertions!.Single(item => item.DeliveryId == receipt.DeliveryId).ElementId == video.Id,
                "The native video or saved receipt changed.");
            if (!replay) continue;
            foreach (var invalid in new[]
            {
                receipt with { Graft = graft with { DeploymentId = Guid.NewGuid() } },
                receipt with { Graft = graft with { CheckpointSha256 = new string('C', 64) } },
                receipt with { Graft = graft with { AdapterSha256 = new string('D', 64) } },
                receipt with { Graft = null },
                receipt with { PeerChecksumVerified = false }
            })
                RejectReplay(invalid);
            video.DataUrl = $"data:{Mime};base64,AAAA";
            RejectReplay(receipt);
            video.DataUrl = url;

            void RejectReplay(PublisherMediaInsertionReceipt different)
            {
                try { state.AddVideo(url, Mime, name, Duration, delivery: different); }
                catch (InvalidOperationException) { return; }
                throw new InvalidOperationException("A conflicting trained video was accepted.");
            }
        }

        Check(state.CurrentPage.Elements.OfType<VideoElement>().Select(x => x.Id).Distinct().Count() == 2 &&
            state.Document.GeneratedMediaInsertions?.Count == 2, "Duplicate or missing videos.");
        if (!replay)
        {
            await using var saved = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            await saved.WriteAsync(System.Text.Encoding.UTF8.GetBytes(files.Serialize(state.Document)), token);
        }
        else Check(await security.RevokeTrustAsync("localgpt"), "Fixture trust cleanup failed.");
        Console.WriteLine($"PASS GRAFT video receiver replay={replay}, {sequence} signed responses, two native objects, integrity controls.");
        return 0;
    }

    // Only the negative controls use synthetic responses after the authentic transfer.
    private static async Task RejectCorruptedChunksAsync(PublisherGeneratedMediaService download, VideoPeer transport,
        Guid correlation, List<JsonElement> chunks, CancellationToken token)
    {
        foreach (var mutation in new[] { "unsigned", "identity", "bytes" })
        {
            var index = 0;
            transport.ExchangeAsync = request =>
            {
                var raw = chunks[index++];
                var mode = OneWireSecurityMode.EncryptedAndSigned;
                if (index == 2)
                {
                    var payload = JsonNode.Parse(raw.GetRawText())!;
                    if (mutation == "unsigned") mode = OneWireSecurityMode.None;
                    if (mutation == "identity") payload["Graft"]!["AdapterSha256"] = new string('E', 64);
                    if (mutation == "bytes")
                    {
                        var bytes = raw.GetProperty("Data").GetBytesFromBase64();
                        bytes[0] ^= 1;
                        payload["Data"] = Convert.ToBase64String(bytes);
                    }
                    raw = JsonSerializer.SerializeToElement(payload);
                }
                return Task.FromResult(new OneWireEnvelope
                {
                    SourcePeerId = "localgpt", MessageType = OneWireMessageType.WorkResult,
                    CapabilityKey = request.CapabilityKey, SecurityMode = mode, Properties = new() { ["Media"] = raw }
                });
            };
            try { await download.DownloadAsync("localgpt", correlation, "video", token); }
            catch (InvalidDataException) when (index == (mutation == "bytes" ? chunks.Count : 2)) { continue; }
            throw new InvalidOperationException($"Unexpected receiver result for {mutation}.");
        }
    }

    // The test transport exchanges only short-lived public tickets and sealed frames.
    private sealed class Exchange(string directory, CancellationToken token)
    {
        public async Task SendAsync(string name, string value)
        {
            var path = Path.Combine(directory, name);
            await using (var file = new FileStream(path + ".tmp", FileMode.CreateNew, FileAccess.Write, FileShare.None))
                await file.WriteAsync(System.Text.Encoding.UTF8.GetBytes(value), token);
            File.Move(path + ".tmp", path);
        }

        public async Task<string> ReceiveAsync(string name)
        {
            var path = Path.Combine(directory, name);
            while (!File.Exists(path)) await Task.Delay(25, token);
            var file = new FileInfo(path);
            Check(file.LinkTarget is null && file.Length is > 0 and < 65536, "Unexpected test frame.");
            return await File.ReadAllTextAsync(path, token);
        }
    }

    private static void Check(bool ok, string reason)
    {
        if (!ok) throw new InvalidOperationException(reason);
    }
}

// Replace only the connection with an offline test exchange.
public class VideoPeer : DispatchProxy
{
    public Func<OneWireEnvelope, Task<OneWireEnvelope>> ExchangeAsync { get; set; } = null!;
    private OneWireEnvelope? request;

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        switch (targetMethod?.Name)
        {
            case "get_State": return new OrganicConnectionState { PeerId = "localgpt", IsLinked = true, IsConnected = true };
            case nameof(ILocalGptConnectionService.SendEnvelopeAsync):
                request = (OneWireEnvelope)args![0]!;
                return Task.FromResult(request.MessageId);
            case nameof(ILocalGptConnectionService.WaitForResultAsync):
                if (request is null || (Guid)args![0]! != request.MessageId)
                    throw new InvalidOperationException("Wrong request id.");
                return ExchangeAsync(request);
            default: throw new NotSupportedException(targetMethod?.Name);
        }
    }
}
