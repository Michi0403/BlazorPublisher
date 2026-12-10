using System.Security.Cryptography;
using System.Text.Json;
using LocalGPT.WireProtocol;
using Microsoft.Extensions.DependencyInjection;
using PublisherStudio.BusinessObjects;
using PublisherStudio.Services;
using PublisherStudio.Services.OrganicPlugins;

internal static class WorkbookCrashRecovery
{
    private const int ExpectedCrash = 97;
    private const string Peer = "codex-workbook-crash-fixture";
    private const string Definition = """{"sheetName":"July Inventory","rows":[["Item","Quantity"],["Acorn",18],["Chipmunk",2],["Total",{"sum":"B2:B3"}]]}""";

    private sealed record SavedEffect(Guid MessageId, Guid CorrelationId, Guid SessionId, Guid PublicationId, Guid PageId,
        Guid ObjectId, string Sha256, int ByteLength);

    internal static async Task<int> RunAsync(IServiceProvider services, string directory, bool recover)
    {
        var evidencePath = Path.Combine(directory, "workbook-crash-effect.json");
        var receiver = services.GetServices<IOrganicExecutableCapabilityHandler>()
            .Single(handler => handler is PublisherDocumentCreateOrganicHandler);
        var registry = services.GetRequiredService<IPublisherEditorSessionRegistry>();
        var insertion = services.GetRequiredService<PublisherAiDocumentInsertionService>();
        var recovery = services.GetRequiredService<PublicationRecoveryService>();
        if (!recover)
        {
            var messageId = Guid.NewGuid();
            var correlationId = Guid.NewGuid();
            var session = registry.Register(id => Task.FromResult(insertion.DescribeSession(id)), async request =>
            {
                var result = await insertion.CreateDocumentAsync(request, (_, _) => throw new Exception("Unexpected external export."));
                Check(result.Success && result.SessionId != Guid.Empty && result.Workbook is not null &&
                    result.DocumentBytes is { Length: > 0 }, "Workbook save completed before fault injection.");
                var saved = new SavedEffect(messageId, correlationId, result.SessionId, result.PublicationId, result.PageId,
                    result.ObjectId, result.Workbook!.Sha256, result.DocumentBytes!.Length);
                await File.WriteAllTextAsync(evidencePath, JsonSerializer.Serialize(saved));
                Console.WriteLine("FAULT injected after native publication save and before the handler's protected receipt completion");
                Environment.Exit(ExpectedCrash);
                return result;
            }, _ => throw new Exception("Unexpected publication export."));
            await receiver.ExecuteAsync(Envelope(messageId, correlationId, session));
            throw new Exception("The fixture did not exit inside the target editor callback.");
        }

        var expected = JsonSerializer.Deserialize<SavedEffect>(await File.ReadAllTextAsync(evidencePath))!;
        var snapshot = await recovery.TryReadLatestAsync();
        Check(snapshot is not null && snapshot.DocumentId == expected.PublicationId, "The original native snapshot survives the process exit.");
        var files = services.GetRequiredService<PublicationFileService>();
        var store = services.GetRequiredService<OrganicDocumentCreationStore>();
        var transfers = services.GetRequiredService<OrganicFileTransferStore>();
        var json = services.GetRequiredService<IOrganicPluginProtocolCodec>().JsonOptions;
        var document = files.Deserialize(snapshot!.Json);
        var native = document.Pages.Single(page => page.Id == expected.PageId).Elements.OfType<SpreadsheetElement>().Single();
        Check(native.Id == expected.ObjectId && native.WorkbookContent.Length == expected.ByteLength &&
            Convert.ToHexString(SHA256.HashData(native.WorkbookContent)) == expected.Sha256, "Exact original native object and bytes survived.");

        Check(await StatusAsync(Peer, expected.CorrelationId, expected.SessionId, authenticated: false) is null &&
            await StatusAsync("different-peer", expected.CorrelationId, expected.SessionId) is null &&
            await StatusAsync(Peer, Guid.NewGuid(), expected.SessionId) is null &&
            await StatusAsync(Peer, expected.CorrelationId, Guid.NewGuid()) is null, "The exact authenticated owner alone may recover the pending effect.");

        var originalBytes = native.WorkbookContent;
        using var substituted = JsonDocument.Parse("""{"sheetName":"Substituted","rows":[[25]]}""");
        native.WorkbookContent = services.GetRequiredService<SpreadsheetDocumentService>().CreateVerifiedWorkbook(substituted.RootElement).Bytes;
        await recovery.SaveAsync(document.Id, document.Name, document.ModifiedUtc, files.Serialize(document));
        Check(await StatusAsync(Peer, expected.CorrelationId, expected.SessionId) is null, "Different native workbook bytes cannot confirm the prepared effect.");
        try
        {
            await receiver.ExecuteAsync(Envelope(expected.MessageId, expected.CorrelationId, expected.SessionId));
            throw new Exception("A hash mismatch started a second creation.");
        }
        catch (InvalidOperationException exception) when (exception.Message.Contains("outcome is unconfirmed", StringComparison.Ordinal)) { }
        native.WorkbookContent = originalBytes;
        await recovery.SaveAsync(document.Id, document.Name, document.ModifiedUtc, files.Serialize(document));

        var unrelated = new PublicationDocument();
        await recovery.SaveAsync(unrelated.Id, unrelated.Name, unrelated.ModifiedUtc, files.Serialize(unrelated));
        Check((await recovery.TryReadLatestAsync())?.DocumentId == unrelated.Id, "The original publication is no longer the latest manifest entry.");
        var replies = await Task.WhenAll(
            StatusAsync(Peer, expected.CorrelationId, expected.SessionId), StatusAsync(Peer, expected.CorrelationId, expected.SessionId));
        foreach (var properties in replies)
        {
            Check(properties is not null && properties["Status"].GetString() == nameof(OneWireWorkStatus.Completed),
                "Signed status completed from the known original publication.");
            using var result = JsonDocument.Parse(properties!["ResultJson"].GetString()!);
            CheckResult(result.RootElement);
        }
        CheckResult(JsonSerializer.SerializeToElement(await receiver.ExecuteAsync(Envelope(expected.MessageId, expected.CorrelationId, expected.SessionId))));
        var reopened = await recovery.ReadDocumentJsonAsync(expected.PublicationId, default);
        Check(reopened is not null && files.Deserialize(reopened).Pages.SelectMany(page => page.Elements).OfType<SpreadsheetElement>().Count() == 1,
            "Status and exact replay did not insert again or require the original interactive session.");
        Console.WriteLine("PASS true process exit after native save, owner and content controls, targeted restart proof, concurrent receipt recovery and one native workbook");
        return 0;

        Task<Dictionary<string, JsonElement>?> StatusAsync(string peer, Guid correlation, Guid session, bool authenticated = true) =>
            store.GetStatusPropertiesAsync(peer, expected.MessageId, correlation, session, authenticated, transfers, json);

        void CheckResult(JsonElement result)
        {
            var receipt = result.GetProperty("DocumentCreation");
            var bytes = result.GetProperty("DocumentBytes").GetBytesFromBase64();
            Check(receipt.GetProperty("ObjectId").GetGuid() == expected.ObjectId &&
                receipt.GetProperty("SessionId").GetGuid() == expected.SessionId &&
                receipt.GetProperty("PublicationId").GetGuid() == expected.PublicationId &&
                receipt.GetProperty("PageId").GetGuid() == expected.PageId &&
                receipt.GetProperty("Workbook").GetProperty("Sha256").GetString() == expected.Sha256 &&
                bytes.AsSpan().SequenceEqual(originalBytes), "The recovered result is bound to the exact saved workbook, original object and session.");
        }
    }

    private static OneWireEnvelope Envelope(Guid messageId, Guid correlationId, Guid sessionId)
    {
        using var workbook = JsonDocument.Parse(Definition);
        return new OneWireEnvelope
        {
            MessageId = messageId,
            CorrelationId = correlationId,
            MessageType = OneWireMessageType.Invoke,
            SourcePeerId = Peer,
            CapabilityKey = OrganicDocumentCreationStore.Capability,
            Properties = new() { ["Parameters"] = JsonSerializer.SerializeToElement(
                new { kind = "spreadsheet", title = "Workbook crash fixture", sessionId, workbook = workbook.RootElement }) }
        };
    }

    private static void Check(bool success, string stage)
    {
        if (!success) throw new InvalidOperationException(stage);
    }
}
