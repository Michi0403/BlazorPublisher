using System.IO.Compression;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Xml.Linq;
using LocalGPT.WireProtocol;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using PublisherStudio.BusinessObjects;
using PublisherStudio.Services;
using PublisherStudio.Services.Configuration;
using PublisherStudio.Services.OrganicPlugins;
using PublisherStudio.Services.UserExperience;

internal static class TypedWorkbookDelivery
{
    private sealed record RestartFixture(Guid MessageId, Guid CorrelationId, Guid SessionId, Guid PublicationId,
        Guid PageId, Guid ObjectId, string Sha256);

    internal static async Task<int> RunAsync(bool replay, string scratchDirectory, bool trainedImageOnly = false,
        bool crashWorkbook = false, bool trainedTranscript = false, bool goalWorkbook = false, bool trainedVideo = false,
        bool storyStatus = false, bool workbookOrder = false)
    {
        var root = Path.GetFullPath(scratchDirectory);
        Directory.CreateDirectory(root);
        var profile = Path.Combine(root, "profile");
        Directory.CreateDirectory(profile);
        Environment.SetEnvironmentVariable("LOCALAPPDATA", profile);
        Environment.SetEnvironmentVariable("XDG_DATA_HOME", profile);
        // macOS resolves the current profile through Foundation, which reads CFFIXED_USER_HOME at process start.
        var appData = Path.GetFullPath(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData,
            Environment.SpecialFolderOption.DoNotVerify));
        if (OperatingSystem.IsMacOS() &&
            !appData.StartsWith(profile + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            throw new InvalidOperationException("Set CFFIXED_USER_HOME to the dedicated test profile before launching this process.");

        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            ContentRootPath = Path.GetFullPath("src/PublisherStudio.Web")
        });
        builder.Logging.ClearProviders();
        builder.Services.AddDataProtection()
            .SetApplicationName("PublisherStudio.TypedWorkbookDeliveryFixture")
            .PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(profile, "keys")));
        builder.Services.AddHttpClient();
        builder.Services.AddSingleton<ISystemVariableStoreService>(new SystemVariableStoreService(builder.Configuration));
        builder.Services.AddSingleton<FamilyWireJsonConventions>();
        builder.Services.AddPublisherStudioApplication(builder.Configuration, NullLogger.Instance);
        await using var app = builder.Build();
        await using var scope = app.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        if (trainedImageOnly)
            return await TrainedImageDelivery.RunAsync(services, root, replay);
        if (trainedVideo || storyStatus || workbookOrder)
            return await TrainedWireDelivery.RunAsync(services, root, replay, storyStatus, workbookOrder);
        if (crashWorkbook)
            return await WorkbookCrashRecovery.RunAsync(services, root, replay);
        if (trainedTranscript)
            return await TrainedTranscriptDelivery.RunAsync(services, root, replay);
        var state = services.GetRequiredService<EditorStateService>();
        var recovery = services.GetRequiredService<PublicationRecoveryService>();
        var registry = services.GetRequiredService<IPublisherEditorSessionRegistry>();
        var deliveries = services.GetRequiredService<OrganicDocumentCreationStore>();
        var insertion = services.GetRequiredService<PublisherAiDocumentInsertionService>();
        var receiver = services.GetServices<IOrganicExecutableCapabilityHandler>()
            .Single(handler => handler is PublisherDocumentCreateOrganicHandler);
        var invocations = 0;
        var session = registry.Register(id => Task.FromResult(insertion.DescribeSession(id)),
            request =>
            {
                invocations++;
                return insertion.CreateDocumentAsync(request, (_, _) => throw new Exception("Unexpected external export"));
            },
            _ => throw new Exception("Unexpected publication export"));

        using var workbook = JsonDocument.Parse("""
            {
              "sheetName": "Inventory & costs",
              "rows": [
                ["Item", "Quantity", "Approved", "Batch"],
                ["  Acorn\r\nNorth  ", 18, true, "0018"],
                ["Chipmunk", 2, false, null],
                ["Total", {"sum":"B2:B3"}, null, "=HYPERLINK literal"]
              ]
            }
            """);
        var fixtureFile = Path.Combine(root, "restart-fixture.json");
        var resultFile = Path.Combine(root, "workbook.xlsx");
        var resultJsonFile = Path.Combine(root, "workbook-result.json");
        if (replay)
        {
            var fixture = JsonSerializer.Deserialize<RestartFixture>(await File.ReadAllTextAsync(fixtureFile))!;
            var saved = await recovery.TryReadLatestAsync();
            Check(saved is not null && saved.DocumentId == fixture.PublicationId, "Native autosave is available after process restart.");
            state.LoadRecovery(saved!.Json);
            var prior = state.CurrentPage.Elements.OfType<SpreadsheetElement>().Single();
            Check(state.Document.Id == fixture.PublicationId && state.CurrentPage.Id == fixture.PageId &&
                prior.Id == fixture.ObjectId && session != fixture.SessionId, "Reopen exact effect in a new editor session.");
            CheckWorkbook(prior.WorkbookContent!, fixture.Sha256);
            var envelope = BuildEnvelope(fixture.MessageId, fixture.CorrelationId, fixture.SessionId, workbook.RootElement, goalWorkbook);
            Check(await deliveries.ApprovalTargetWarningAsync(envelope, registry) is null,
                "A known protected request remains replayable when its original editor is gone.");
            var receipts = await Task.WhenAll(receiver.ExecuteAsync(envelope), receiver.ExecuteAsync(envelope));
            var originalBytes = await File.ReadAllBytesAsync(resultFile);
            using var initial = JsonDocument.Parse(await File.ReadAllTextAsync(resultJsonFile));
            await CheckStatusReconciliationAsync(services, fixture, envelope.SourcePeerId, initial.RootElement);
            foreach (var receipt in receipts)
            {
                var response = JsonSerializer.SerializeToElement(receipt);
                Check(response.GetProperty("ObjectId").GetGuid() == fixture.ObjectId &&
                    response.GetProperty("SessionId").GetGuid() == fixture.SessionId, "Replay returned the original identity.");
                Check(response.GetProperty("DocumentBytes").GetBytesFromBase64().SequenceEqual(originalBytes),
                    "Retry after a lost acknowledgement re-offered the exact workbook.");
            }
            Check(invocations == 0 && state.CurrentPage.Elements.OfType<SpreadsheetElement>().Count() == 1,
                "Concurrent retries did not dispatch any additional mutation.");
            using var conflicting = JsonDocument.Parse("""{"sheetName":"Inventory & costs","rows":[["Item"],["Replacement"]]}""");
            try
            {
                await receiver.ExecuteAsync(BuildEnvelope(fixture.MessageId, fixture.CorrelationId, fixture.SessionId, conflicting.RootElement, goalWorkbook));
                throw new Exception("Conflicting replay was accepted.");
            }
            catch (InvalidOperationException exception) when (exception.Message.Contains("different request", StringComparison.Ordinal)) { }
            Console.WriteLine("PASS restart/reopen, authenticated status and lost acknowledgement, concurrent exact replay, stable effect count, conflicting input rejection");
            return 0;
        }

        await CheckAiAssistRequestAsync(services, registry, insertion.DescribeSession(session), root);
        var notifications = services.GetRequiredService<IUserNotificationService>();
        foreach (var stateToCheck in Enum.GetValues<OneWireWorkStatus>())
        {
            var outcome = notifications.ReportOrganicApproval(new OrganicPluginWorkItem
            {
                CapabilityKey = "publisher.document.create", Status = stateToCheck, Error = "private exception detail"
            }, false, "NativeDelivery");
            Check((outcome.Severity == UserNotificationSeverity.Success) == (stateToCheck == OneWireWorkStatus.Completed),
                "Only a completed action can show a green notification.");
            Check(!outcome.Message.Contains("private exception detail", StringComparison.Ordinal), "Avoid leaking exception text.");
            if (stateToCheck == OneWireWorkStatus.Failed)
                Check(outcome.Severity == UserNotificationSeverity.Error && outcome.Persistent &&
                    outcome.Message.Contains("refresh open editors", StringComparison.Ordinal),
                    "A failed workbook creation must give actionable recovery guidance.");
        }
        var work = services.GetRequiredService<IOrganicWorkCoordinator>();
        var unsigned = BuildEnvelope(Guid.NewGuid(), Guid.NewGuid(), session, workbook.RootElement);
        var refused = await work.ReceiveAsync(unsigned);
        Check(refused.Status == OneWireWorkStatus.Declined && refused.Error.Contains("MFA-verified", StringComparison.Ordinal),
            "An unsigned typed workbook is refused before PublisherStudio approval.");
        var legacy = BuildEnvelope(Guid.NewGuid(), Guid.NewGuid(), session, workbook.RootElement);
        legacy.Properties!["Parameters"] = JsonSerializer.SerializeToElement(new
        {
            kind = "spreadsheet", title = "Legacy approval control", content = "Item,Quantity\nAcorn,18", sessionId = session
        });
        var requested = await work.ReceiveAsync(legacy);
        Check(requested.Status == OneWireWorkStatus.PendingApproval && invocations == 0,
            "Legacy CSV retains its ordinary approval route and neither request executed.");

        foreach (var rejected in new[]
        {
            """{"sheetName":"Inventory","rows":[[null],[null]]}""",
            """{"sheetName":"Inventory","rows":[["Quantity"],[2],[{"sum":"Other!B2:B3"}]]}""",
            """{"sheetName":"Inventory","rows":[["Total"],[{"sum":"A2:A3"}],[1]]}""",
            """{"sheetName":"Inventory","rows":[[1234567890123456]]}""",
            """{"sheetName":"Invalid/Sheet","rows":[["Value"]]}"""
        })
        {
            using var invalid = JsonDocument.Parse(rejected);
            try
            {
                await receiver.ExecuteAsync(BuildEnvelope(Guid.NewGuid(), Guid.NewGuid(), session, invalid.RootElement));
                throw new Exception("Invalid typed workbook was inserted.");
            }
            catch (InvalidOperationException exception) when (exception.Message.StartsWith("The content was rejected", StringComparison.Ordinal)) { }
        }
        Check(!state.CurrentPage.Elements.OfType<SpreadsheetElement>().Any(), "Invalid input left no spreadsheet effect.");

        // The approved LocalGPT workbook handoff uses the Goal ID for both request and correlation.
        var operation = Guid.NewGuid();
        var sent = BuildEnvelope(operation, goalWorkbook ? operation : Guid.NewGuid(), session, workbook.RootElement, goalWorkbook);
        var stale = BuildEnvelope(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), workbook.RootElement);
        Check(await deliveries.ApprovalTargetWarningAsync(stale, registry) is not null &&
            await deliveries.ApprovalTargetWarningAsync(sent, registry) is null &&
            await deliveries.ApprovalTargetWarningAsync(legacy, registry) is null &&
            !state.CurrentPage.Elements.OfType<SpreadsheetElement>().Any(),
            "A stale editor blocks a new workbook before approval. Valid and legacy targets remain available without creation.");
        var result = JsonSerializer.SerializeToElement(await receiver.ExecuteAsync(sent));
        var verified = result.GetProperty("DocumentCreation").GetProperty("Workbook");
        var digest = verified.GetProperty("Sha256").GetString()!;
        Check(verified.GetProperty("ContentSha256").GetString() ==
            Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(workbook.RootElement))),
            "Receipt binds the exact compact signed workbook input.");
        Check(verified.GetProperty("RowCount").GetInt32() == 4 && verified.GetProperty("ColumnCount").GetInt32() == 4 &&
            verified.GetProperty("PopulatedCellCount").GetInt32() == 14 && verified.GetProperty("FormulaCount").GetInt32() == 1 &&
            verified.GetProperty("Verifier").GetString() == "publisherstudio.xlsx-typed-v1", "Receipt records semantic verification details.");
        var bytes = result.GetProperty("DocumentBytes").GetBytesFromBase64();
        CheckWorkbook(bytes, digest);
        var objectId = result.GetProperty("ObjectId").GetGuid();
        var onCanvas = state.CurrentPage.Elements.OfType<SpreadsheetElement>().Single();
        Check(onCanvas.Id == objectId && onCanvas.WorkbookContent!.SequenceEqual(bytes), "The canvas and transferred workbook match.");
        var recoveryFile = await recovery.TryReadLatestAsync();
        Check(recoveryFile is not null, "Typed creation could be reopened before acknowledging it.");
        // Preserve the request for a separate process as if the sender never received the first response.
        await File.WriteAllTextAsync(fixtureFile, JsonSerializer.Serialize(new RestartFixture(sent.MessageId, sent.CorrelationId, session,
            state.Document.Id, state.CurrentPage.Id, objectId, digest)));
        await File.WriteAllBytesAsync(resultFile, bytes);
        await File.WriteAllTextAsync(resultJsonFile, result.GetRawText());
        Console.WriteLine("PASS native one-sheet workbook, typed cells, formula/cache, input and artifact hashes, pre-acknowledgement recovery, real-session AI Assist request, input and approval controls");
        return 0;
    }

    private static async Task CheckAiAssistRequestAsync(IServiceProvider services, IPublisherEditorSessionRegistry registry,
        PublisherEditorSessionSnapshot target, string root)
    {
        var connection = DispatchProxy.Create<ILocalGptConnectionService, CapturingCouncilConnection>();
        var capture = (CapturingCouncilConnection)connection;
        var directory = await services.GetRequiredService<IOrganicCapabilityCatalog>().GetCapabilitiesAsync();
        var sender = new PublisherWorkbookCouncilRequestService(connection, registry,
            services.GetRequiredService<IOrganicPermissionStore>(), services.GetRequiredService<IOptions<OrganicPluginOptions>>(),
            services.GetRequiredService<IFileLocalizationService>(),
            NullLogger<PublisherWorkbookCouncilRequestService>.Instance);
        var goalId = Guid.NewGuid();
        var resultCorrelation = Guid.NewGuid();
        string Display(JsonElement payload) => sender.DescribeStatus(new OrganicPluginWorkItem
        {
            CorrelationId = resultCorrelation, Status = OneWireWorkStatus.Completed,
            Request = new() { MessageType = OneWireMessageType.WorkResult, Properties = new() { ["ResultJson"] = payload } }
        });
        var reply = JsonSerializer.Serialize(new { GoalExecution = new { GoalId = goalId, State = "NeedsApproval" } });
        Check(Display(JsonSerializer.SerializeToElement(reply)).Contains($"Goal {goalId:D} needs your review"),
            "A completed wire exchange must preserve the Goal's review state.");
        var failed = JsonSerializer.SerializeToElement(new { goalExecution = new { goalId, state = "Failed" } });
        Check(Display(failed).Contains($"Goal {goalId:D} failed"), "An object result must preserve the failed Goal.");
        foreach (var legacy in new[] { "{}", "unreadable", """{"goalExecution":{"state":"Completed"}}""" })
            Check(Display(JsonSerializer.SerializeToElement(legacy)).Contains("still needs verification"),
                "A legacy, malformed or unbound response cannot establish delivery.");
        var council = new OneWireCapabilityDescriptor
        {
            Key = "council.run", IsEnabled = true, IsOnline = true, Skills = ["publisher-panel", "general", "spreadsheet-team", "fixture-team"]
        };
        capture.State.RemoteCapabilities.Add(council);
        Check(!sender.IsAvailable(directory), "A legacy LocalGPT Council does not enable the typed workbook profile.");
        council.UiActivationKeys.Add("localgpt.council.verified-typed-workbook");
        Check(sender.IsAvailable(directory), "The linked Council advertises the typed workbook profile.");

        Check(sender.ResolveTeamKey("auto") == "spreadsheet-team" && sender.ResolveTeamKey("fixture-team") == "fixture-team",
            "Workbook Auto selects the advertised spreadsheet team even when a panel preset appears first. Explicit overrides are respected.");
        council.Skills = ["publisher-panel", "general"];
        Check(sender.ResolveTeamKey("auto") == "general", "Workbook Auto uses the advertised general fallback when a spreadsheet team is unavailable.");
        council.Skills = ["publisher-panel"];
        CheckTeamUnavailable("auto");
        CheckTeamUnavailable("fixture-team");
        council.Skills = ["publisher-panel", "spreadsheet-team", "fixture-team"];
        var request = new OneWireCouncilRequest { TeamKey = sender.ResolveTeamKey("auto"), ModelNames = ["fixture-model"] };
        var correlation = await sender.SubmitAsync(request, target, "Make a worksheet with one row", "Fixture workbook", directory);
        Check(correlation == capture.Correlation && capture.Request == request && capture.SendCount == 1,
            "The verified workbook profile sends one ordinary Council request.");
        using var context = JsonDocument.Parse(request.ExternalProjectContextJson);
        Check(context.RootElement.GetProperty("SessionId").GetGuid() == target.Id &&
            context.RootElement.GetProperty("WorkbookDeliveryBoundary").GetString() == "VerifiedTypedWorkbook" &&
            context.RootElement.GetProperty("Page").GetInt32() == target.CurrentPage &&
            context.RootElement.GetProperty("WorkbookTitle").GetString() == "Fixture workbook" &&
            !context.RootElement.TryGetProperty("ExactWorksheetName", out _) &&
            context.RootElement.GetProperty("PublisherPeerId").GetString() == $"publisherstudio:{Environment.MachineName}" &&
            request.RequestedOrganicCapabilities.SequenceEqual(["publisher.document.create"]) &&
            request.MaxContextTokens == 16384 && request.MaxOutputTokens == 4096 &&
            request.TeamKey == "spreadsheet-team" && request.ModelNames.SequenceEqual(["fixture-model"]),
            "The request binds the live session and exact typed route, preserves preferences, and uses bounded defaults.");
        Check(request.Prompt.Contains("the entire final answer", StringComparison.OrdinalIgnoreCase) &&
            request.Prompt.Contains("must be an array of arrays", StringComparison.Ordinal) &&
            request.Prompt.Contains("LocalGPT validates the worksheet, requests approvals", StringComparison.Ordinal) &&
            !request.Prompt.Contains("organic.plugin.invoke", StringComparison.Ordinal) &&
            !request.Prompt.Contains("dxai_tools_invoke", StringComparison.Ordinal) &&
            !request.Prompt.Contains("publisher.text.proposal.request", StringComparison.Ordinal) &&
            !request.Prompt.Contains(target.Id.ToString("D"), StringComparison.Ordinal),
            "Model input requires a cell matrix and leaves the original destination and dispatch with the application.");
        var exampleLine = request.Prompt.Split('\n').Single(line => line.StartsWith('{'));
        using var example = JsonDocument.Parse(exampleLine);
        var exampleRows = example.RootElement.GetProperty("rows");
        Check(example.RootElement.EnumerateObject().Select(property => property.Name).SequenceEqual(["sheetName", "rows"]) &&
            example.RootElement.GetProperty("sheetName").GetString() == "Inventory" &&
            exampleRows.GetArrayLength() == 3 && exampleRows[0][0].GetString() == "Item" &&
            exampleRows[0][1].GetString() == "Quantity" && exampleRows[1][0].GetString() == "Example" &&
            exampleRows[1][1].GetInt32() == 2 && exampleRows[2][0].GetString() == "Total" &&
            exampleRows[2][1].GetProperty("sum").GetString() == "B2:B2",
            "The prompt includes a valid example with ordered cell arrays, a number, and the supported SUM object.");

        Check(!sender.SupportsExactName(), "Legacy workbook peers keep the original title and sheet behavior.");
        async Task RejectName(string name)
        {
            try { await sender.SubmitAsync(request, target, "Test", "Document", directory, name); }
            catch (InvalidOperationException) { return; }
            throw new Exception("The Council accepted an unsupported or invalid worksheet lock.");
        }
        await RejectName("Seed inventory");
        council.UiActivationKeys.Add("localgpt.council.exact-workbook-sheet-v1");
        Check(sender.SupportsExactName(), "Exact names require the additional Council capability.");
        foreach (var invalid in new[] { " ", "a/b", "sheet'", "tab\tname", new string('a', 32) })
            await RejectName(invalid);
        Check(capture.SendCount == 1, "Invalid worksheet names did not send any requests.");
        await sender.SubmitAsync(request, target, "Test", "Document", directory, "Seed inventory");
        using var locked = JsonDocument.Parse(request.ExternalProjectContextJson);
        Check(capture.SendCount == 2 && locked.RootElement.GetProperty("ExactWorksheetName").GetString() == "Seed inventory" &&
            locked.RootElement.GetProperty("WorkbookTitle").GetString() == "Document" &&
            !request.Prompt.Contains("Seed inventory", StringComparison.Ordinal), "Exact sheet names travel separately from model output and the title.");

        var balances = "Acorn North | 16 | 5 | 3\r\nChipmunk | 9 | 0 | 7";
        async Task RejectBalances(string input)
        {
            try { await sender.SubmitAsync(request, target, "Test", "Document", directory, balanceRows: input); }
            catch (InvalidOperationException) { return; }
            throw new Exception("Invalid or unsupported balance input reached the transport.");
        }
        await RejectBalances(balances);
        council.UiActivationKeys.Add("localgpt.council.workbook-balances-v1");
        foreach (var invalid in new[] { " ", "Item|4|9", "|1|2|3", "A|-2|3|4", "A|2|0.5|1", "A|1|2|3|4",
            "A|1|2|3\n A |2|3|4", "A|2147483648|0|0", new string('a', 4097) })
            await RejectBalances(invalid);
        Check(capture.SendCount == 2, "Invalid balances must not be sent.");
        await sender.SubmitAsync(request, target, "Check the two closing balances.", "Typed workbook fixture", directory,
            "Inventory & costs", balances);
        using var checkedRequest = JsonDocument.Parse(request.ExternalProjectContextJson);
        var rows = checkedRequest.RootElement.GetProperty("WorkbookBalanceRows");
        Check(capture.SendCount == 3 && rows.GetArrayLength() == 2 && rows[0][0].GetString() == "Acorn North" &&
            rows[1][3].GetInt32() == 7 && request.Prompt.Contains(rows.GetRawText(), StringComparison.Ordinal),
            "The original movements reach both the Council and the separate editor context.");
        await File.WriteAllTextAsync(Path.Combine(root, "balance-context.json"), request.ExternalProjectContextJson);
        Console.WriteLine("PASS balance input, capability negotiation and invalid movement controls");

        target.CurrentPage++;
        try
        {
            await sender.SubmitAsync(request, target, "Make a worksheet with one row", "Fixture workbook", directory);
            throw new Exception("A stale editor page was submitted.");
        }
        catch (InvalidOperationException exception) when (exception.Message.Contains("selected editor or page changed", StringComparison.Ordinal)) { }
        Check(capture.SendCount == 3, "A changed editor page did not dispatch another Council request.");

        void CheckTeamUnavailable(string selection)
        {
            try { sender.ResolveTeamKey(selection); }
            catch (InvalidOperationException) { return; }
            throw new Exception("A missing workbook team was silently replaced with a panel preset.");
        }
    }

    public class CapturingCouncilConnection : DispatchProxy
    {
        public OrganicConnectionState State { get; } = new() { IsConnected = true, IsLinked = true, PeerId = "codex-fixture-localgpt" };
        public Guid Correlation { get; } = Guid.NewGuid();
        public int SendCount { get; private set; }
        public OneWireCouncilRequest? Request { get; private set; }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            if (targetMethod?.Name == "get_State") return State;
            if (targetMethod?.Name == nameof(ILocalGptConnectionService.SendCouncilRequestAsync) && args?[0] is OneWireCouncilRequest request)
            {
                Request = request;
                SendCount++;
                return Task.FromResult(Correlation);
            }
            throw new NotSupportedException($"Unexpected fixture call {targetMethod?.Name}.");
        }
    }

    private static async Task CheckStatusReconciliationAsync(IServiceProvider services, RestartFixture fixture, string peerId, JsonElement initial)
    {
        var store = services.GetRequiredService<OrganicDocumentCreationStore>();
        var transfers = services.GetRequiredService<OrganicFileTransferStore>();
        var json = services.GetRequiredService<IOrganicPluginProtocolCodec>().JsonOptions;
        Check(await ReadStatusAsync(peerId, fixture.CorrelationId, fixture.SessionId, authenticated: false) is null,
            "An unsigned request cannot reconcile a typed workbook.");
        Check(await ReadStatusAsync(peerId + "-other", fixture.CorrelationId, fixture.SessionId) is null,
            "Another authenticated peer cannot reconcile this workbook.");
        Check(await ReadStatusAsync(peerId, Guid.NewGuid(), fixture.SessionId) is null,
            "A different correlation cannot reconcile this workbook.");
        Check(await ReadStatusAsync(peerId, fixture.CorrelationId, Guid.NewGuid()) is null,
            "A different target session cannot reconcile this workbook.");

        var properties = await ReadStatusAsync(peerId, fixture.CorrelationId, fixture.SessionId);
        Check(properties is not null && properties["Status"].GetString() == nameof(OneWireWorkStatus.Completed),
            "A fresh protected status request returned a completed work result.");
        using var reconciled = JsonDocument.Parse(properties!["ResultJson"].GetString()!);
        Check(JsonElement.DeepEquals(initial, reconciled.RootElement) &&
            JsonElement.DeepEquals(properties["DocumentCreation"], reconciled.RootElement.GetProperty("DocumentCreation")),
            "The normal result payload and authenticated top-level receipt match the original delivery exactly.");

        Task<Dictionary<string, JsonElement>?> ReadStatusAsync(string requester, Guid correlation, Guid session, bool authenticated = true) =>
            store.GetStatusPropertiesAsync(requester, fixture.MessageId, correlation, session, authenticated, transfers, json);
    }

    private static OneWireEnvelope BuildEnvelope(Guid messageId, Guid correlationId, Guid sessionId, JsonElement workbook,
        bool goalWorkbook = false) =>
        new OneWireEnvelope
        {
            MessageId = messageId,
            CorrelationId = correlationId,
            CapabilityKey = OrganicDocumentCreationStore.Capability,
            MessageType = OneWireMessageType.Invoke,
            SourcePeerId = goalWorkbook ? "localgpt" : "codex-typed-workbook-fixture",
            Properties = new()
            {
                ["Parameters"] = goalWorkbook
                    ? JsonSerializer.SerializeToElement(new { kind = "spreadsheet", title = "Typed workbook fixture", sessionId, page = 1, workbook })
                    : JsonSerializer.SerializeToElement(new { kind = "spreadsheet", title = "Typed workbook fixture", sessionId, workbook })
            }
        };

    private static void CheckWorkbook(byte[] bytes, string sha256)
    {
        Check(Convert.ToHexString(SHA256.HashData(bytes)) == sha256, "Independent workbook file digest.");
        using var zip = new ZipArchive(new MemoryStream(bytes, writable: false));
        XNamespace main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        using var workbook = zip.GetEntry("xl/workbook.xml")!.Open();
        Check((string?)XDocument.Load(workbook).Descendants(main + "sheet").Single().Attribute("name") == "Inventory & costs",
            "Independently reopened worksheet name.");
        using var sheet = zip.GetEntry("xl/worksheets/sheet1.xml")!.Open();
        var cells = XDocument.Load(sheet).Descendants(main + "c").ToDictionary(cell => (string)cell.Attribute("r")!);
        Check(cells.Count == 14 && !cells.ContainsKey("D3") && !cells.ContainsKey("C4"), "Null cells remain absent.");
        Check((string?)cells["A1"].Descendants(main + "t").Single() == "Item" &&
            (string?)cells["B1"].Descendants(main + "t").Single() == "Quantity" &&
            (string?)cells["A2"].Descendants(main + "t").Single() == "  Acorn\r\nNorth  ", "Headers and literal text survived.");
        Check((string?)cells["B2"].Attribute("t") == "n" && (string?)cells["B2"].Element(main + "v") == "18" &&
            (string?)cells["D2"].Attribute("t") == "inlineStr" && (string?)cells["D2"].Descendants(main + "t").Single() == "0018",
            "Numbers and text identifiers retain their types.");
        Check((string?)cells["C2"].Attribute("t") == "b" && (string?)cells["C2"].Element(main + "v") == "1" &&
            (string?)cells["C3"].Attribute("t") == "b" && (string?)cells["C3"].Element(main + "v") == "0", "Boolean types survive.");
        Check((string?)cells["B4"].Element(main + "f") == "SUM(B2:B3)" &&
            (string?)cells["B4"].Element(main + "v") == "20" && cells["D4"].Element(main + "f") is null,
            "Approved formula and cache match independently calculated result, and formula-like text remains literal.");
    }

    private static void Check(bool success, string stage)
    {
        if (!success) throw new InvalidOperationException(stage);
    }
}
