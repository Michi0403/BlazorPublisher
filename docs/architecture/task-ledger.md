# PublisherStudio release task ledger

## 5.4.3 · Sheepish Sandpiper

- **Partial** — Verify explicit FFmpeg setup and readable third-party terms in each native installer.

## 5.4.2 · Modest Marmoset

- **Partial** — Controller wheel and mapping persistence have an event test. Check focus, text, touch, layer controls, and website export on hardware.

- **Partial** — Verify user folders from setup through first launch and File → Storage on SteamOS. Desktop, Gaming Mode and paired workbook acceptance remain open.

- **Partial** — [Controller actions](../index.md#controller-shortcuts) use the focused surface, mapped button prompts and the existing editor commands. Simulated frames cover cursor snapping, the ribbon return route and one paw per press. Check physical selection, movement, swapping, mixed input and focus return on the Deck.
- **Partial** — The exported player uses its existing page commands for standard gamepads. Test direct playback and button focus on the target browser with touch, media and interactive panels. The editor paw and device settings stay out of exported pages.
- **Partial** — The Steam Deck validation record in `maintenance/validation/VALIDATION-20261228-STEAMOS.md` covers the quarterly chart, spreadsheet formula and HTML output, FFmpeg conversion and the live video playhead. The web and Setup assemblies both reported 5.4.2.0. Test opening the saved publication and running the downloaded site in Edge, preserving heading semantics through RichEdit and operating the editor with actual gamepads and touch.

## 5.4.1 · Shy Shrew

- **Partial** for File → Storage. The local service checks user roots, skips links and separates metadata from text previews. Run `build/Test-StorageFolders.ps1` after the development build. Interactive editor checks and native Windows and Linux runs remain open.
- **Closed** for the paired workbook check from 5.4.0. A paired browser received the approved spreadsheet on a second page with the original page preserved and a native formula returning eight.

## 5.4.0 · Meek Mink

- **Partial** for document placement. Flexible orders can append one page without changing existing frames. Explicit page approvals remain pinned. Verify the paired mobile download and its formula before release.

## 5.3.8 · Mumbling Mole

- **Closed** for the portable text conversion checks. The maintained export test covers Markdown, JSON, UTF-8, range selection, original document integrity and rejected input.
- **Partial** for document delivery. The session registry test checks a selected destination, a closed tab, a unique reconnect and an ambiguous reconnect. Placement checks protect the existing title. A paired development run returned a readable PDF with the publication in the background.
- **Partial** for media review. An approved Edge tab still reached LocalGPT and local OCR read all four lines. Verify recording, editable Story placement, input devices and website export on the installed build before publication.

## 5.3.7 · Lost Lemur

- **Partial** — Upgrade the editor, Spreadsheet and website export assets together to 26.2.3 with .NET 10.0.16. Verify the signed package on an installed Mac and open an exported site offline.

## 5.3.6 · Klutzy Kiwi

- **Partial** — 5.3.5 was withdrawn because the Mac package restricted access to root. Verify the replacement on an installed Mac before publication. The release scripts are unchanged.

## 5.3.5 · Jittery Jackrabbit

- **Closed in source** — preserve the existing one-click installation and local ZIP options, choose a fixed source by command line and use the website after GitHub network failures. The maintained test is `tests/InstallerReleaseSource`.
- **Verified** all three 5.3.4 Windows pairs offline and over HTTPS. Cross-publishing and both PowerShell installer checks passed. The [Windows runner](https://github.com/Michi0403/BlazorPublisher/actions/runs/49424776352) tested setup help with standard input closed, invalid source arguments and simulated GitHub outages.
- **Pending** a native Windows installation and upgrade. See the [5.3.5 changes](https://github.com/Michi0403/BlazorPublisher/blob/main/maintenance/changelogs/CHANGELOG-v5.3.5.md).

## 5.3.4 · Inept Impala

- **Published** [v534](https://github.com/Michi0403/BlazorPublisher/releases/tag/v534) at `bdc13abc`. Verified all 26 public file hashes and the four notarized Mac installers. The [download page](https://localgptbymichi0403.legendarymichi.eu/publisherstudio#downloads) serves ten installer and application files directly.

- **Closed** release naming in the editor and Help. The application title carries the paired codename while protocol versions and filenames retain their numeric format.

- **Closed** the multi-tab page feedback loop. Two editor tabs stayed open while the active publisher served a protected loopback HLS stream. A two-second fragment decoded to 120 frames with stereo audio.
- **Closed** missing FFmpeg guidance in Media Converter and Streaming Studio. A macOS browser check kept the chosen MP4 across installation and completed a VP9/Opus export. The portable NativeDelivery checks cover all platform instructions, gated Council requests, cancellation and repeated page notifications.
- **Partial** for hands-on Windows and Linux installation and advice from a paired production Council. The regression test uses a controlled Council response.

## 5.3.3 candidate — optional stock balance checks

- **Implemented** in AI Assist, the workbook request service and all six application catalogs. An offline test covers capability negotiation, input rejection and the separate movement rows.
- **Open** for installed qualification with LocalGPT 8.5.0, editor sleep and reopen, explicit approval, signed delivery and replay. See the [5.3.3 changes](https://github.com/Michi0403/BlazorPublisher/blob/main/maintenance/changelogs/CHANGELOG-v5.3.3.md).

## 5.3.2 candidate — workbook and approval recovery

- **Closed in source and isolated tests** — the exact tab name uses a negotiated Council capability. Both approval surfaces check the targeted editor and show execution outcomes. Existing receipts remain replayable. See `PublisherWorkbookCouncilRequestService`, `OrganicDocumentCreationStore`, `UserNotificationService` and `tests/NativeDelivery/TypedWorkbookDelivery.cs`.
- **Partial** — the running 5.3.0 editor disappeared in a background tab while a Council request was pending. Retest the candidate pair with editor sleep, normal save and reopen, trust renewal and trained media. [5.3.2 qualification scope](https://github.com/Michi0403/BlazorPublisher/blob/main/maintenance/changelogs/CHANGELOG-v5.3.2.md).
- **Deferred** — optional build and signing work across trusted LocalGPT hosts belongs to the following version. Existing open architecture tasks below remain in force.

## 4.3.4 — Paired LocalGPT semantic-goal recovery

- **Closed (source implementation, runtime unverified):** preserve optional stable LocalGPT goal identity in the existing Council result bridge. Evidence: `PublisherAiBridgeService.cs`; `tests/static/test_goal_identity_release.py`.
- **Deferred:** full typed PublisherStudio media/render/publish execution handlers beyond existing 4.3.3 interfaces; requires service-by-service capability mapping and runtime verification.
- **Deferred:** direct PublisherStudio UI recovery control. No unapproved or browser-self-attested retry may be added; local operator approval must be designed before exposing such an action.
- **Deferred:** end-to-end multi-application runtime and DevExpress validation; unavailable in this source-only environment.

## 4.4.2 — macOS PowerShell release preflight repair

- **Closed (source change, macOS execution not verified):** make the Chromium documentation browser profile root `browser-profiles` beneath the configured repository-owned documentation cache, matching the existing release compatibility policy. Evidence: `build/Build-Documentation.ps1`; enforced by `build/Assert-PowerShellCompatibility.ps1`.
- **Closed (source change, Debug execution not verified):** wire the same non-optional compatibility preflight into non-design-time Visual Studio/MSBuild Web builds and the direct local-development entrypoint. Evidence: `Directory.Build.targets`, `Build-LocalDevelopment.ps1`, and the added parity assertion in `build/Assert-PowerShellCompatibility.ps1`.
- **Deferred:** Panel/Div Studio module-level organic functions, DevExpress AI routing, Report Designer and embedded offline AI in exported sites. The separate unfinished Panel/Div Studio 4.4.2 prototype is intentionally not part of this build-fix baseline.
- **Deferred:** reproduce the reported simultaneous LocalGPT/PublisherStudio debugger conflict with the actual Visual Studio launch configurations; the available logs prove only successful individual application startup/build.

## 4.5.1 — Application tooltip appearance delay

- **Closed (source, offline checked):** tripled PublisherStudio-owned hover/focus tooltip delays; captured native HTML `title` hints through the same runtime; preserved existing dismissal behavior. Evidence: `wwwroot/js/tooltipRuntime.js`, `tests/js/tooltip-delay-4.5.1.test.cjs` and `maintenance/changelogs/CHANGELOG-4.5.1-TOOLTIP-DELAY.md`.
- **Deferred:** verify browser-native and DevExpress-vendor tooltip timing live in the installed application. Separate vendor-owned tooltip widgets may not follow the PublisherStudio runtime delay.

## 4.7.2 — Manual LocalGPT link build follow-up

- **Closed (source fix, compiler not executed):** apply method-local service error diagnostics to `ConnectByWebUrlAsync`, move origin text parsing and error formatting into the existing text service, and bind `DxCheckBox.CheckedChanged` through a typed `bool` callback. Evidence: `LocalGptConnectionService.cs`, `PublicationEditorTextService.cs`, `OrganicPlugins.razor`, and `build/Assert-OneWireReadyNotifications.ps1`.
- **Deferred:** verify Razor generated callbacks and full PowerShell/Visual Studio build on Windows, and exercise both HTTP/HTTPS profile discovery and authenticated 1-Wire connection on a real installation. The offline checks are not a substitute for compilation or runtime proof.

## 4.7.3 — 1-Wire traffic journal

- **Closed (source implementation, compiler and runtime not executed):** journal every 1-Wire packet sent or received over TCP, HTTP/JSON and UDP discovery, with Information metadata lines, Debug payloads, Trace raw frames, live `OrganicPlugins:Traffic` settings and an in-app traffic view. Evidence: `OrganicWireTrafficJournal.cs`, `LocalGptConnectionService.cs`, `OrganicWireHttpController.cs`, `LocalGptDiscoveryHostedService.cs`, `OrganicWireTrafficPanel.razor`; `tests/js/onewire-traffic-journal-473.test.cjs`.
- **Deferred:** confirm on a real installation that both journals (PublisherStudio and LocalGPT 7.0.1) show matching sequences for one linked session, that `Redacted` masks the expected fields, and that a busy link keeps the traffic view responsive.

## 4.7.5: AI Assist delivery and prerender guard

- **Closed (source implementation, compiler and runtime not executed):**
  - Tracking of each AI Assist request until its Council result arrives:
    - A finished result without a proposal call becomes a proposal for the authorized target.
    - A proposal that waits for LocalGPT approval is announced instead of being duplicated.
    - Errors become notifications.
  - The prerendered `/organic-plugins` instance no longer calls browser storage.
  - Evidence: `AiAssistDeliveryTracker.cs`, `OrganicPlugins.razor`; `tests/js/ai-assist-delivery-475.test.cjs`.
- **Deferred:** confirm on a real installation with LocalGPT 7.0.4:
  - Story and spreadsheet AI Assist requests are inserted exactly once, both with and without a LocalGPT proposal approval.
  - Reloading the page logs no interop errors.

## 4.8.1: Create wire (publisher.document.create, publisher.sessions.list)

- **Closed (source implementation, compiler and runtime not executed):** approved creation of a native spreadsheet or text object from LocalGPT, and a read-only list of open editor sessions. Evidence: `PublisherEditorSessionRegistry.cs`, `PublisherDocumentCreateOrganicHandler.cs`, `PublisherSessionsListOrganicHandler.cs`, `PublisherAiDocumentInsertionService.CreateDocument`, `publisher-dx-functions.json`.
- **Partial:** `presentation: visible` selects the new object and its page but does not open the spreadsheet or story editor dialog; `silent` keeps the user's page and selection. Text content is plain text (the existing proposal path); no Markdown/HTML conversion.
- **Deferred:** confirm on a real installation with LocalGPT 7.2.0 that both approvals appear, the object is created once, undo removes it, and two open browser tabs require a sessionId.

## 4.8.2 - Document creation settings

- **Closed (source implementation, compiler and runtime not executed):** the fixed content limit, title length and editor timeouts of 4.8.1 moved to `OrganicPlugins:DocumentCreation` (`OrganicDocumentCreationOptions`); no constant remains in the handler or registry.

## 5.0.1 — Second-rate Salamander

- Aligned the PublisherStudio web and installer versions for testing with LocalGPT 7.8.10.
- Pending live verification on the target systems: generated images display and generated video plays on the PublisherStudio canvas, with previews and downloads available in LocalGPT Chat.

## 5.0.5 — Generated media integrity

- **Closed:** PublisherStudio verifies generated PNG, MP4 and WAV bytes when a paired LocalGPT provides a checksum. The receiver rejects checksums that change or disappear mid-transfer and continues to read receipts from older LocalGPT versions.
- **Partial:** Windows builds and reconnection to the paired LocalGPT passed. Full native PublisherStudio generation, insertion and playback evidence is pending.
- **Deferred:** rerun the native macOS packaging and cross-host application workflows on reachable devices.

## 5.0.8 — AI Chat in the editor and Div Studio

- **Implemented:** separate palette entries for Chat and AI Chat, shared AI Chat provider settings, LocalGPT-linked shortcuts, independent OpenAI-compatible routing, visible slow-response and error feedback, and provider settings in website exports. Evidence: `ChatAiSettings.razor`, `PublicationRibbon.razor`, `PanelStudio.razor`, `componentRuntime.js`, and `chat-provider-catalog.test.cjs`.
- **Verified in the Windows UI:** discovered AI Chat through the editor and Div Studio, received replies from a paired LocalGPT in the AI Chat preview, and exported single-file and structured websites with the configured same-origin path.
- **Remaining verification:** a deployed exported site's backend and the native macOS application running this version.

## 5.1.3 — Fixed-canvas AI Chat

- **Implemented:** Panel Studio can fit an AI Chat to a fixed canvas. The standalone export retains responsive sizing for that view.
- **Pending acceptance:** Installed phone-canvas and standalone HTML workflows are listed in the five-system acceptance runbook.

## 5.2.3 — Council workbook receipts

- Failed and unreported Council outcomes surface as errors. Completed requests prompt for workbook review and apply.
- The Windows editor can place a spreadsheet frame, apply its workbook, and reopen Sheet1.
- Authenticated Council edits and exact cell read-back remain open.
