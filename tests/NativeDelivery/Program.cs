using System.Diagnostics;
using System.IO.Compression;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Xml.Linq;
using LocalGPT.WireProtocol;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using PublisherStudio.BusinessObjects;
using PublisherStudio.Services;
using PublisherStudio.Services.Configuration;
using PublisherStudio.Services.MediaConversion;
using PublisherStudio.Services.OrganicPlugins;

if (args.Contains("-version") || args.Contains("-encoders"))
{
    switch (Environment.GetEnvironmentVariable("PUBLISHER_TEST_FFMPEG_MODE"))
    {
        case "slow": await Task.Delay(TimeSpan.FromMinutes(1)); break;
        case "bad": return 7;
        case "malformed": Console.WriteLine("invalid output"); return 0;
    }
    Console.WriteLine(args.Contains("-version") ? "ffmpeg version test" : "Encoders:\n V..... = Video\n V..... libx264 test");
    return 0;
}

if (args is [var phase, var scratchDirectory] && phase is "--typed-workbook-create" or "--typed-workbook-replay")
    return await TypedWorkbookDelivery.RunAsync(phase == "--typed-workbook-replay", scratchDirectory);
if (args is ["--workbook-order-request", var orderDirectory])
    return await TypedWorkbookDelivery.RunAsync(false, orderDirectory, workbookOrder: true);
if (args is [var goalPhase, var goalDirectory] && goalPhase is "--goal-workbook-create" or "--goal-workbook-replay")
    return await TypedWorkbookDelivery.RunAsync(goalPhase == "--goal-workbook-replay", goalDirectory, goalWorkbook: true);
if (args is [var crashPhase, var crashDirectory] && crashPhase is "--typed-workbook-crash-save" or "--typed-workbook-crash-recover")
    return await TypedWorkbookDelivery.RunAsync(crashPhase == "--typed-workbook-crash-recover", crashDirectory, crashWorkbook: true);
if (args is [var imagePhase, var imageDirectory] && imagePhase is "--trained-image-create" or "--trained-image-replay")
    return await TypedWorkbookDelivery.RunAsync(imagePhase == "--trained-image-replay", imageDirectory, trainedImageOnly: true);
if (args is [var videoPhase, var videoDirectory] && videoPhase is "--trained-video-create" or "--trained-video-replay")
    return await TypedWorkbookDelivery.RunAsync(videoPhase == "--trained-video-replay", videoDirectory, trainedVideo: true);
if (args is [var statusPhase, var statusDirectory] && statusPhase is "--story-status-read" or "--story-status-replay")
    return await TypedWorkbookDelivery.RunAsync(statusPhase == "--story-status-replay", statusDirectory, storyStatus: true);

if (args is [var transcriptPhase, var transcriptDirectory] && transcriptPhase is "--trained-transcript-create" or "--trained-transcript-replay")
    return await TypedWorkbookDelivery.RunAsync(transcriptPhase == "--trained-transcript-replay", transcriptDirectory, trainedTranscript: true);

if (args is ["--saved-trust-renewal", var trustDirectory])
    return await SavedTrustRenewal.RunAsync(trustDirectory);

if (args is ["--ffmpeg-guidance"])
{
    await FfmpegGuidanceChecks.RunAsync();
    return 0;
}

if (args.Length is < 1 or > 2 || !(OperatingSystem.IsWindows() || OperatingSystem.IsLinux()))
    throw new ArgumentException("Run from the repository root on Windows or Linux. Pass the FFmpeg path and optionally a new JSON evidence file path.");

var isolated = Directory.CreateTempSubdirectory("publisher-codex-native-");
Environment.SetEnvironmentVariable("LOCALAPPDATA", isolated.FullName);
Environment.SetEnvironmentVariable("XDG_DATA_HOME", isolated.FullName);
var fixture = Path.Combine(AppContext.BaseDirectory, $"probe-{Guid.NewGuid():N}{(OperatingSystem.IsWindows() ? ".exe" : "")}");
try
{
    var contentRoot = Path.GetFullPath("src/PublisherStudio.Web");
    var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = contentRoot });
    builder.Logging.ClearProviders();
    builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
    {
        ["PublisherStudio:FFmpegPath"] = fixture,
        ["PublisherStudio:FFmpegProbeTimeoutSeconds"] = "2"
    });
    builder.Services.AddDataProtection().UseEphemeralDataProtectionProvider();
    builder.Services.AddHttpClient();
    builder.Services.AddSingleton<ISystemVariableStoreService>(new SystemVariableStoreService(builder.Configuration));
    builder.Services.AddSingleton<FamilyWireJsonConventions>();
    builder.Services.AddPublisherStudioApplication(builder.Configuration, NullLogger.Instance);
    await using var app = builder.Build();
    await using var scope = app.Services.CreateAsyncScope();
    var services = scope.ServiceProvider;
    await FfmpegGuidanceChecks.RunAsync(services);
    var routes = Enumerable.Range(1, 172).Select(index => $"Ollama — model @ http://codex-test-{index}:11434").ToArray();
    var routeParser = services.GetRequiredService<PublicationEditorTextService>();
    var envelopeFactory = services.GetRequiredService<IOrganicWireEnvelopeFactory>();
    var codec = services.GetRequiredService<IOrganicPluginProtocolCodec>();
    var council = new OneWireCouncilRequest { Prompt = "Codex testing", TeamKey = "custom", ModelNames = routeParser.ParsePreferredAiModels(string.Join('\n', routes)) };
    var outbound = envelopeFactory.CreateCouncilEnvelope(council, "codex-publisher", "codex-localgpt");
    var serialized = outbound.Properties!["CouncilRequest"].Deserialize<OneWireCouncilRequest>(codec.JsonOptions)!;
    Check(serialized.TeamKey == "custom" && serialized.ModelNames.SequenceEqual(routes), "172 ordered host-qualified routes serialized in the sender envelope");
    council.ModelNames.Add(new string('x', 257));
    try { envelopeFactory.CreateCouncilEnvelope(council, "codex-publisher", "codex-localgpt"); throw new Exception("Invalid route silently dropped"); }
    catch (ArgumentException) { }
    var conversion = services.GetRequiredService<IMediaConversionService>();
    Check(!(await conversion.GetCapabilitiesAsync()).Available, "Missing explicit FFmpeg");
    File.Copy(Environment.ProcessPath!, fixture);
    var firstProbe = await conversion.GetCapabilitiesAsync();
    Check(firstProbe.Available && firstProbe.Encoders.SequenceEqual(["libx264"]), "Installed encoder inventory");
    File.SetLastWriteTimeUtc(fixture, DateTime.UtcNow.AddMinutes(-5));
    Environment.SetEnvironmentVariable("PUBLISHER_TEST_FFMPEG_MODE", "bad");
    Check(!(await conversion.GetCapabilitiesAsync()).Available, "Replacement exit failure invalidates cache");
    Environment.SetEnvironmentVariable("PUBLISHER_TEST_FFMPEG_MODE", "malformed");
    Check(!(await conversion.GetCapabilitiesAsync()).Available, "Malformed probe output rejected");
    Environment.SetEnvironmentVariable("PUBLISHER_TEST_FFMPEG_MODE", "slow");
    var timer = Stopwatch.StartNew();
    var timeout = await conversion.GetCapabilitiesAsync();
    Check(!timeout.Available && timeout.InstallationHint.Contains("timed out") && timer.Elapsed < TimeSpan.FromSeconds(15), "Bounded hung probe");
    using (var cancel = new CancellationTokenSource(300))
    {
        try { await conversion.GetCapabilitiesAsync(cancel.Token); throw new Exception("Probe ignored caller cancellation"); }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested) { }
    }
    Environment.SetEnvironmentVariable("PUBLISHER_TEST_FFMPEG_MODE", null);
    Check((await conversion.GetCapabilitiesAsync()).Available, "Retry after cancellation and failure");

    var state = services.GetRequiredService<EditorStateService>();
    var files = services.GetRequiredService<PublicationFileService>();
    var insertion = services.GetRequiredService<PublisherAiDocumentInsertionService>();
    var registry = services.GetRequiredService<IPublisherEditorSessionRegistry>();
    var sessionId = registry.Register(id => Task.FromResult(insertion.DescribeSession(id)),
        request => insertion.CreateDocumentAsync(request, (_, _) => throw new Exception("Unexpected external export")),
        _ => throw new Exception("Unexpected publication export"));
    var receiver = services.GetServices<IOrganicExecutableCapabilityHandler>().Single(item => item is PublisherDocumentCreateOrganicHandler);
    var creations = new Dictionary<string, Guid>();
    foreach (var (kind, content) in new[] { ("text", "Codex testing native Word content"), ("spreadsheet", "Item,Count\nAcorn,42") })
    {
        var envelope = new OneWireEnvelope
        {
            MessageId = Guid.NewGuid(), CorrelationId = Guid.NewGuid(), SourcePeerId = "codex-testing",
            Properties = new() { ["Parameters"] = JsonSerializer.SerializeToElement(new { kind, title = "Codex testing", content, sessionId }) }
        };
        var first = JsonSerializer.SerializeToElement(await receiver.ExecuteAsync(envelope));
        var second = JsonSerializer.SerializeToElement(await receiver.ExecuteAsync(envelope));
        var objectId = first.GetProperty("ObjectId").GetGuid();
        Check(objectId == second.GetProperty("ObjectId").GetGuid() && state.CurrentPage.Elements.Count(item => item.Id == objectId) == 1, $"{kind} deduplicated native object");
        creations.Add(kind, objectId);
    }

    var probePath = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(args[0]))!, OperatingSystem.IsWindows() ? "ffprobe.exe" : "ffprobe");
    var deliveries = new List<(string Kind, PublisherMediaInsertionReceipt Receipt, string DataUrl, Guid ObjectId)>();
    var peer = DispatchProxy.Create<ILocalGptConnectionService, ChunkPeer>();
    var fixturePeer = (ChunkPeer)(object)peer;
    var download = new PublisherGeneratedMediaService(peer, codec, services.GetRequiredService<IOptions<OrganicPluginOptions>>(),
        NullLogger<PublisherGeneratedMediaService>.Instance);
    foreach (var (kind, ext, type, input) in new[] {
        ("picture", "png", "image/png", "color=c=red:s=64x48"),
        ("audio", "wav", "audio/wav", "sine=frequency=440:duration=1"),
        ("video", "mp4", "video/mp4", "color=c=blue:s=64x48:r=5:d=1") })
    {
        var path = Path.Combine(isolated.FullName, $"fixture.{ext}");
        var start = new ProcessStartInfo(args[0]) { UseShellExecute = false, CreateNoWindow = true };
        foreach (var arg in new[] { "-v", "error", "-f", "lavfi", "-i", input }) start.ArgumentList.Add(arg);
        if (kind == "picture") { start.ArgumentList.Add("-frames:v"); start.ArgumentList.Add("1"); }
        start.ArgumentList.Add(path);
        using var process = Process.Start(start)!;
        await process.WaitForExitAsync();
        Check(process.ExitCode == 0, $"Produce real {ext} fixture");
        var bytes = await File.ReadAllBytesAsync(path);
        var digest = Convert.ToHexString(SHA256.HashData(bytes));
        fixturePeer.Source = bytes;
        fixturePeer.ContentType = type;
        fixturePeer.Digest = digest;
        var requestId = Guid.NewGuid();
        var asset = (await download.DownloadAsync(ChunkPeer.PeerId, requestId, kind, default))!;
        Check(asset.Bytes.SequenceEqual(bytes) && asset.Sha256 == digest && asset.PeerChecksumVerified, $"{kind} transferred chunk content and SHA-256");
        fixturePeer.Digest = new string('F', 64);
        try { await download.DownloadAsync(ChunkPeer.PeerId, requestId, kind, default); throw new Exception("Damaged transfer accepted"); }
        catch (InvalidDataException) { }
        var metadata = await InspectAsync(probePath, path, kind);
        var receipt = new PublisherMediaInsertionReceipt(asset.DeliveryId, state.Document.Id, state.CurrentPage.Id, Guid.Empty, type,
            asset.Bytes.Length, asset.Sha256, asset.PeerChecksumVerified) { ImageSize = metadata.Size, DurationSeconds = metadata.Duration };
        var dataUrl = $"data:{type};base64,{Convert.ToBase64String(asset.Bytes)}";
        var created = Insert(state, kind, receipt, dataUrl);
        Check(Insert(state, kind, receipt, dataUrl).Id == created.Id, $"{kind} replay before save");
        deliveries.Add((kind, receipt, dataUrl, created.Id));
    }

    var nativeFile = Path.Combine(isolated.FullName, "codex-test.publication.json");
    await File.WriteAllTextAsync(nativeFile, files.Serialize(state.Document));
    await using var reopenedScope = app.Services.CreateAsyncScope();
    var reopened = reopenedScope.ServiceProvider.GetRequiredService<EditorStateService>();
    reopened.Load(await File.ReadAllTextAsync(nativeFile));
    var story = reopened.CurrentPage.Elements.OfType<TextFrameElement>().Single(item => item.Id == creations["text"]);
    Check(ReadXml(story.DocumentContent, "word/document.xml").Value.Contains("Codex testing native Word content"), "Reopened DOCX text");
    var sheet = reopened.CurrentPage.Elements.OfType<SpreadsheetElement>().Single(item => item.Id == creations["spreadsheet"]);
    var cells = ReadXml(sheet.WorkbookContent, "xl/worksheets/sheet1.xml").Descendants().Where(node => node.Name.LocalName == "c").ToDictionary(node => (string)node.Attribute("r")!, node => node.Value);
    Check(cells["A2"] == "Acorn" && cells["B2"] == "42", "Reopened XLSX cell values");
    var receipts = reopened.Document.GeneratedMediaInsertions ?? throw new Exception("Native media insertion records missing");
    foreach (var (kind, receipt, dataUrl, id) in deliveries)
    {
        var record = receipts.Single(item => item.DeliveryId == receipt.DeliveryId);
        var native = Insert(reopened, kind, receipt, dataUrl);
        var source = native switch { ImageFrameElement image => image.DataUrl, PublicationMediaElement media => media.DataUrl, _ => "" };
        Check(record.ElementId == id && native.Id == id && source == dataUrl && record.Sha256 == receipt.Sha256 &&
            reopened.CurrentPage.Elements.Count(item => item.Id == id) == 1 && receipts.Count == 3, $"Reopened {kind} verified bytes and replay");
        var reopenedPath = Path.Combine(isolated.FullName, $"reopened-{kind}");
        await File.WriteAllBytesAsync(reopenedPath, Convert.FromBase64String(source[(source.IndexOf(',') + 1)..]));
        var measured = await InspectAsync(probePath, reopenedPath, kind);
        Check(record.ImageSize?.Width == measured.Size?.Width && record.ImageSize?.Height == measured.Size?.Height &&
            record.DurationSeconds == measured.Duration, $"Reopened {kind} metadata matches measured native bytes");
        try { Insert(reopened, kind, receipt with { Sha256 = new string('F', 64) }, dataUrl); throw new Exception("Conflicting replay accepted"); }
        catch (InvalidOperationException) { }
        try { Insert(reopened, kind, receipt with { PageId = Guid.NewGuid() }, dataUrl); throw new Exception("Changed destination accepted"); }
        catch (InvalidOperationException) { }
    }
    registry.Unregister(sessionId);
    if (args.Length == 2)
    {
        var evidence = new
        {
            runUtc = DateTimeOffset.UtcNow, actor = "Codex testing", productVersion = "5.2.9",
            mode = "isolated receiver services, scripted peer transport, real native serialization and FFprobe",
            approvalsExercised = false, liveTransportExercised = false, applicationRestartExercised = false, trainingInput = false,
            council = new { stage = "outbound serialization", selected = routes.Length, serialized = serialized.ModelNames.Count,
                exactOrder = serialized.ModelNames.SequenceEqual(routes) },
            publicationId = reopened.Document.Id, pageId = reopened.CurrentPage.Id,
            documents = new[] {
                new { kind = "DOCX", story.Id, length = story.DocumentContent.Length, sha256 = Convert.ToHexString(SHA256.HashData(story.DocumentContent)), readback = "Codex testing native Word content" },
                new { kind = "XLSX", sheet.Id, length = sheet.WorkbookContent.Length, sha256 = Convert.ToHexString(SHA256.HashData(sheet.WorkbookContent)), readback = "A2=Acorn, B2=42" } },
            reopenedMedia = receipts, nativeObjectCount = reopened.CurrentPage.Elements.Count,
            rejected = new[] { "invalid selected route", "chunk digest mismatch", "replay with conflicting digest", "replay to different page" }
        };
        await using var target = new FileStream(args[1], FileMode.CreateNew);
        await JsonSerializer.SerializeAsync(target, evidence, new JsonSerializerOptions { WriteIndented = true });
    }
    return 0;
}
finally
{
    File.Delete(fixture);
    isolated.Delete(recursive: true);
}

static PublicationElement Insert(EditorStateService state, string kind, PublisherMediaInsertionReceipt receipt, string dataUrl) => kind switch
{
    "picture" => state.AddImage(dataUrl, "Codex test", pixelWidth: 64, pixelHeight: 48, delivery: receipt),
    "audio" => state.AddAudio(dataUrl, receipt.ContentType, "Codex test", 1, delivery: receipt),
    "video" => state.AddVideo(dataUrl, receipt.ContentType, "Codex test", 1, delivery: receipt),
    _ => throw new ArgumentOutOfRangeException(nameof(kind))
};

static XElement ReadXml(byte[] bytes, string part)
{
    using var archive = new ZipArchive(new MemoryStream(bytes));
    using var entry = archive.GetEntry(part)!.Open();
    return XElement.Load(entry);
}

static async Task<(PictureImageSize? Size, double? Duration)> InspectAsync(string probePath, string path, string kind)
{
    var start = new ProcessStartInfo(probePath) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
    foreach (var arg in new[] { "-v", "error", "-show_entries", "stream=codec_type,width,height:format=duration", "-of", "json", path })
        start.ArgumentList.Add(arg);
    using var process = Process.Start(start)!;
    var output = await process.StandardOutput.ReadToEndAsync();
    await process.WaitForExitAsync();
    if (process.ExitCode != 0) throw new Exception($"ffprobe failed on {kind} bytes");
    using var report = JsonDocument.Parse(output);
    var stream = report.RootElement.GetProperty("streams")[0];
    if (stream.GetProperty("codec_type").GetString() != (kind == "audio" ? "audio" : "video"))
        throw new Exception($"Unexpected {kind} stream");
    PictureImageSize? size = null;
    double? duration = null;
    if (kind != "audio")
    {
        size = new() { Width = stream.GetProperty("width").GetInt32(), Height = stream.GetProperty("height").GetInt32() };
        if (size.Width != 64 || size.Height != 48) throw new Exception($"Unexpected {kind} dimensions");
    }
    if (kind != "picture")
    {
        duration = double.Parse(report.RootElement.GetProperty("format").GetProperty("duration").GetString()!, System.Globalization.CultureInfo.InvariantCulture);
        if (!double.IsFinite(duration.Value) || Math.Abs(duration.Value - 1) > .05) throw new Exception($"Unexpected {kind} duration");
    }
    return (size, duration);
}

static void Check(bool success, string stage)
{
    if (!success) throw new Exception(stage);
    Console.WriteLine($"PASS {stage}");
}

// Script only the transport boundary. Decoding, chunk assembly, hashing and native insertion run in the product.
public class ChunkPeer : DispatchProxy
{
    public const string PeerId = "codex-fixture-peer";
    public byte[] Source { get; set; } = [];
    public string ContentType { get; set; } = "";
    public string Digest { get; set; } = "";
    public Func<int, PublisherMediaGraftProvenance?>? GraftForOffset { get; set; }
    public Func<int, OneWireSecurityMode>? SecurityForOffset { get; set; }
    private OneWireEnvelope? request;

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        switch (targetMethod?.Name)
        {
            case "get_State": return new OrganicConnectionState { PeerId = PeerId, IsLinked = true, IsConnected = true };
            case nameof(ILocalGptConnectionService.SendEnvelopeAsync):
                request = (OneWireEnvelope)args![0]!;
                return Task.FromResult(request.MessageId);
            case nameof(ILocalGptConnectionService.WaitForResultAsync):
                var parameters = request!.Properties!["Parameters"];
                var offset = parameters.EnumerateObject().Single(item => item.Name.Equals("offset", StringComparison.OrdinalIgnoreCase)).Value.GetInt32();
                var count = parameters.EnumerateObject().Single(item => item.Name.Equals("count", StringComparison.OrdinalIgnoreCase)).Value.GetInt32();
                var chunk = Source.AsSpan(offset, Math.Min(Math.Min(count, Math.Max(1, Source.Length / 2)), Source.Length - offset)).ToArray();
                return Task.FromResult(new OneWireEnvelope
                {
                    SourcePeerId = PeerId, CapabilityKey = request.CapabilityKey, MessageType = OneWireMessageType.WorkResult,
                    SecurityMode = SecurityForOffset?.Invoke(offset) ?? OneWireSecurityMode.None,
                    Properties = new() { ["Media"] = JsonSerializer.SerializeToElement(new
                    {
                        Status = "Ready", ArtifactId = "fixture", FileName = "codex-test", ContentType, Length = Source.Length, Offset = offset, Data = chunk, Sha256 = Digest,
                        Graft = GraftForOffset?.Invoke(offset)
                    }) }
                });
            default: throw new NotSupportedException(targetMethod?.Name);
        }
    }
}
