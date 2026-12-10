using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using LocalGPT.WireProtocol;
using Microsoft.Extensions.DependencyInjection;
using PublisherStudio.BusinessObjects;
using PublisherStudio.Services;
using PublisherStudio.Services.OrganicPlugins;

internal static class TrainedTranscriptDelivery
{
    private const string Peer = "localgpt";
    private const string FixtureText = "  Record the acorn inventory & reopen it.\n\nQuantity: 18.  ";
    private static readonly JsonSerializerOptions Wire = new(JsonSerializerDefaults.Web);
    private sealed record TrainedInput(string Content, PublisherGraftTranscript Transcript);
    private sealed record SavedStory(Guid MessageId, Guid SessionId, Guid PublicationId, Guid PageId,
        Guid ObjectId, PublisherGraftTranscript Source, string DocumentSha256);

    internal static async Task<int> RunAsync(IServiceProvider services, string directory, bool replay)
    {
        var path = Path.Combine(directory, "transcript-restart.json");
        var trainedPath = Path.Combine(directory, "trained-transcript-input.json");
        var trained = File.Exists(trainedPath)
            ? JsonSerializer.Deserialize<TrainedInput>(await File.ReadAllTextAsync(trainedPath), Wire)
            : null;
        var textContent = trained?.Content ?? FixtureText;
        var state = services.GetRequiredService<EditorStateService>();
        var registry = services.GetRequiredService<IPublisherEditorSessionRegistry>();
        var insertion = services.GetRequiredService<PublisherAiDocumentInsertionService>();
        var recovery = services.GetRequiredService<PublicationRecoveryService>();
        var files = services.GetRequiredService<PublicationFileService>();
        var store = services.GetRequiredService<OrganicDocumentCreationStore>();
        var transfers = services.GetRequiredService<OrganicFileTransferStore>();
        var catalog = await services.GetRequiredService<IOrganicCapabilityCatalog>().GetCapabilitiesAsync();
        Check(catalog.Single(item => item.Key == OrganicDocumentCreationStore.Capability).UiActivationKeys.Contains("publisherstudio.transcript.verified"),
            "The live capability catalog advertises verified transcripts.");
        var receiver = services.GetServices<IOrganicExecutableCapabilityHandler>().Single(handler => handler is PublisherDocumentCreateOrganicHandler);
        var work = services.GetRequiredService<IOrganicWorkCoordinator>();
        if (replay)
        {
            var saved = JsonSerializer.Deserialize<SavedStory>(await File.ReadAllTextAsync(path))!;
            var snapshot = await recovery.ReadDocumentJsonAsync(saved.PublicationId, default);
            Check(snapshot is not null, "The approved native Story is available in a fresh process.");
            var document = files.Deserialize(snapshot!);
            var story = document.Pages.Single(item => item.Id == saved.PageId).Elements.OfType<TextFrameElement>().Single(item => item.GraftTranscript is not null);
            Check(story.Id == saved.ObjectId && story.GraftTranscript == saved.Source &&
                saved.DocumentSha256 == Convert.ToHexString(SHA256.HashData(story.DocumentContent)), "Reopened Story retained exact bytes and provenance.");
            ReadStory(story, textContent);
            var options = services.GetRequiredService<IOrganicPluginProtocolCodec>().JsonOptions;
            Check(await store.GetStatusPropertiesAsync(Peer, saved.MessageId, saved.MessageId, saved.SessionId, false, transfers, options) is null,
                "Unprotected status cannot return transcript provenance.");
            var status = await store.GetStatusPropertiesAsync(Peer, saved.MessageId, saved.MessageId, saved.SessionId, true, transfers, options);
            ConfirmReceipt(status!["DocumentCreation"], saved.ObjectId, saved.Source);
            var retry = await receiver.ExecuteAsync(Envelope(saved.MessageId, saved.SessionId, saved.PublicationId, textContent, saved.Source));
            ConfirmReceipt(JsonSerializer.SerializeToElement(retry).GetProperty("DocumentCreation"), saved.ObjectId, saved.Source);
            try
            {
                await receiver.ExecuteAsync(Envelope(saved.MessageId, saved.SessionId, saved.PublicationId, textContent, saved.Source with { AdapterSha256 = new('F', 64) }));
                throw new InvalidOperationException("The same delivery identifier accepted different adapter evidence.");
            }
            catch (InvalidOperationException failure) when (failure.Message.Contains("different request", StringComparison.Ordinal)) { }
            Console.WriteLine("PASS transcript native Story reopen, exact UTF-8 readback, provenance, protected status and duplicate replay");
            return 0;
        }

        var session = registry.Register(id => Task.FromResult(insertion.DescribeSession(id)),
            request => insertion.CreateDocumentAsync(request, (_, _) => throw new InvalidOperationException("Unexpected external export.")),
            _ => throw new InvalidOperationException("Unexpected publication export."));
        var publication = state.Document.Id;
        var source = trained?.Transcript ?? new PublisherGraftTranscript(Guid.NewGuid(), Guid.NewGuid(), "openai/whisper-tiny",
            "169d4a4341b33bc18d8881c4b69c2e104e1cc0af", new('A', 64), new('B', 64), new('C', 64), new('D', 64),
            Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(textContent))), "en");
        var envelope = Envelope(Guid.NewGuid(), session, publication, textContent, source);
        var unsigned = Envelope(Guid.NewGuid(), session, publication, textContent, source);
        unsigned.SecurityMode = OneWireSecurityMode.None;
        var rejected = await work.ReceiveAsync(unsigned);
        Check(rejected.Status == OneWireWorkStatus.Declined && rejected.Error.Contains("MFA-verified", StringComparison.Ordinal),
            "Protection is required even for local transcript delivery.");
        try
        {
            await receiver.ExecuteAsync(Envelope(Guid.NewGuid(), session, publication, textContent, source with { TranscriptSha256 = new('E', 64) }));
            throw new InvalidOperationException("The receiver accepted different approved text.");
        }
        catch (ArgumentException) { }
        try
        {
            await receiver.ExecuteAsync(Envelope(Guid.NewGuid(), session, Guid.NewGuid(), textContent, source));
            throw new InvalidOperationException("The receiver accepted a different publication.");
        }
        catch (InvalidOperationException failure) when (failure.Message.Contains("no longer open", StringComparison.Ordinal)) { }
        var pending = await work.ReceiveAsync(envelope);
        Check(pending.Status == OneWireWorkStatus.PendingApproval && !state.CurrentPage.Elements.OfType<TextFrameElement>().Any(item => item.GraftTranscript is not null),
            "Native Story stays untouched before fresh PublisherStudio approval: " + pending.Status + " " + pending.Error);
        var approved = await work.ApproveAsync(pending.Id);
        Check(approved?.Status == OneWireWorkStatus.Completed, "Approved native Story workflow completed: " + approved?.Error);
        using var result = JsonDocument.Parse(approved!.ResultJson);
        var text = state.CurrentPage.Elements.OfType<TextFrameElement>().Single(item => item.GraftTranscript is not null);
        ReadStory(text, textContent);
        Check(text.GraftTranscript == source, "The real editor object has the exact approved GRAFT provenance.");
        ConfirmReceipt(result.RootElement.GetProperty("DocumentCreation"), text.Id, source);
        await File.WriteAllTextAsync(path, JsonSerializer.Serialize(new SavedStory(envelope.MessageId, session, publication,
            state.CurrentPage.Id, text.Id, source, Convert.ToHexString(SHA256.HashData(text.DocumentContent)))));
        Console.WriteLine("PASS transcript unsigned rejection, content and publication guards, explicit approval, protected receipt and native Story");
        return 0;
    }

    private static OneWireEnvelope Envelope(Guid id, Guid session, Guid publication, string textContent, PublisherGraftTranscript provenance) => new()
    {
        MessageId = id,
        CorrelationId = id,
        MessageType = OneWireMessageType.Invoke,
        SourcePeerId = Peer,
        CapabilityKey = OrganicDocumentCreationStore.Capability,
        SecurityMode = OneWireSecurityMode.EncryptedAndSigned,
        Properties = new() { ["Parameters"] = JsonSerializer.SerializeToElement(new
        {
            kind = "text", content = textContent, title = "Fixture transcript", sessionId = session, publicationId = publication,
            page = 1, transcript = provenance
        }, Wire) }
    };

    private static void ReadStory(TextFrameElement story, string expected)
    {
        using var zip = new ZipArchive(new MemoryStream(story.DocumentContent), ZipArchiveMode.Read);
        using var xml = zip.GetEntry("word/document.xml")!.Open();
        XNamespace ns = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
        var body = XDocument.Load(xml).Root!.Element(ns + "body")!;
        var actual = string.Join('\n', body.Elements(ns + "p").Select(item => string.Concat(item.Descendants(ns + "t").Select(value => value.Value))));
        Check(actual == expected, "The native DOCX preserved escaped characters, line breaks, blank lines and spaces.");
    }

    private static void ConfirmReceipt(JsonElement receipt, Guid objectId, PublisherGraftTranscript source)
    {
        Check(receipt.GetProperty("ObjectId").GetGuid() == objectId &&
            receipt.GetProperty("Transcript").Deserialize<PublisherGraftTranscript>(Wire) == source,
            "The receipt binds the approved source to the same native Story.");
    }

    private static void Check(bool success, string stage)
    {
        if (!success) throw new InvalidOperationException(stage);
    }
}
