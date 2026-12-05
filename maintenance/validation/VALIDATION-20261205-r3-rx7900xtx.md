# PublisherStudio installed acceptance · 20261205-r3 · rx7900xtx

## Run and baseline

Windows 11 Pro x64 26300.9974, win-x64, Intel Core i7-14700K, AMD Radeon RX 7900 XTX, 68,464,369,664 bytes physical RAM. Codex in-app browser. Times use Europe/Berlin on 2026-12-05. Installed PublisherStudio 5.2.2+005c5a1297572d44c98189f77d39d9ac9f2d3da6, PID 3656, C:/Users/micha/AppData/Local/PublisherStudio/winx64/PublisherStudio.Web.exe, http://127.0.0.1:58071. Installed LocalGPT 8.2.9+1006d72586ab30bc049969cab6a2999b085d7256, PID 6608, C:/Users/micha/AppData/Local/LocalGPT/winx64/LocalGPT.exe, http://127.0.0.1:5000. Read-only owner inspection identified the expected single listener per port. Both apps rendered.

PublisherStudio QA and main source base 005c5a1297572d44c98189f77d39d9ac9f2d3da6. LocalGPT QA source base 1006d72586ab30bc049969cab6a2999b085d7256. Both repos use branch codex/qa/20261205-r3/rx7900xtx and path maintenance/validation/VALIDATION-20261205-r3-rx7900xtx.md in their respective repos. See the LocalGPT report for S01–S06, L01–L12 and LM01–LM04 and its separate Ollama route inventory. The active profiles supplied installed evidence. Builds used a distinct QA checkout with a space in its path. No access to other native app installations was used for this report.

Pass applies to the specific mode in the row. Pending means additional evidence is needed. A Blocked row gives the prerequisite for a rerun. Raw build receipts are in artifacts/r3-receipts in the QA checkout and stay local.

## Launcher and source gates

| Case and mode | Status | Expected and observed |
| --- | --- | --- |
| A01 · Installed UI and file serving | Pass | Ribbon and canvas rendered. After browser reload, File → Open publication restored the saved text and layout. The later native file reopened after more testing and displayed SampleWatermark.png on page one. |
| A01 · Reboot and icon first launch | Blocked | Requires an approved maintenance window. |
| A02 · Installed icon reentry | Pending | Original web host served the reopened publication. Exact installed-icon reentry and pre/post PID comparison were not observed; PublisherStudio shortcut was not found in the standard Start Menu/Desktop directories inspected. |
| A03 · Quit/relaunch | Blocked | No approved window for stopping the installed host. Save the fixture and repeat through the owner-run normal launcher. |
| A04 · Windows source gates | Pass | Modern pwsh installer workflow and runtime ownership gates both passed. These use source and fixtures. |
| A04 · Legacy PowerShell entry | Pass | Both installer gates exited 0 under standard Windows PowerShell 5.1 once run with host access. The sandboxed attempt returned AuthorizationManager. Execution policy was unchanged. |
| B01 · Restore | Pass | dotnet restore src/PublisherStudio.Web/PublisherStudio.Web.csproj --verbosity minimal, cold 42.8 s, warm 1.5 s, both exit 0. SDK 10.0.404 on win-x64. Restore used the repository's configured LocalGPT protocol package 2.1.1. |
| B02 · Project Debug and Release | Pass | dotnet build src/PublisherStudio.Web/PublisherStudio.Web.csproj in Debug and Release, 377.3 s and 287.4 s, both exit 0 with zero warnings. |
| B02 · Solution Debug and Release | Pass | dotnet build src/PublisherStudio.sln in Debug and Release, 164.7 s and 162.6 s, both exit 0 with zero warnings. |
| B04 · Preview, apply and repeat | Pass | Clean-Build.ps1 -WhatIf identified 797 items; apply removed 797; repeat removed zero. Custom protected output with its test marker and protocol feed survived; one overlapping root was skipped. Both post-release and post-legacy-build cleanup removed 798 generated items and preserved the native bundle manifest. |
| B04 · Locked file and interrupted cleanup | Pending | Needs protected scratch fixtures and a recorded recovery or lock receipt. |
| B05 · Existing installed app | Pass | Version, listener ownership, ribbon and canvas verified at the installed origin. |
| B05 · Install, upgrade, failure recovery | Blocked | Requires a designated installer session and scratch settings/data retention checks. |
| B06 · Help, HTML/PDF, layout | Pass | Installed Help opened 5.2.2 HTML and the embedded PDF viewer. Source preflight reported 813 HTML/789 API pages and six responsive layout checkpoints. Negative Mermaid fixture failed as expected; 16 exact and between-tier batch-policy checks matched. |
| B06 · Rendered installed PDF labels | Pass | Poppler rendered the installed PDF (2,813 PDF pages). Page 21 shows the complete multiline media, export and 1-Wire labels within their boxes. Page 38 shows both lines of the controller node within its box. |
| B06 · PDF decorative Unicode glyphs | Fail | On installed PDF page 1, Poppler rendered the two halfwidth Japanese punctuation characters U+FF65 and U+FF9F as square boxes on either side of the ornaments. Pet emoji and surrounding text rendered. The build print CSS specifies those characters. |
| B06 · Live HTML Help theme refresh | Fail | Reproduced on the installed Help overview in both directions. The HTML theme changed immediately. The Mermaid node fill stayed dark RGB 31/32/32 after switching to Light and stayed light RGB 236/236/255 after switching to Dark. Refresh applied the new fill, border and label colors. Restored Auto. |
| B06 · Remaining manual and platform checks | Pending | Native macOS/Linux batching and remaining Unicode and CRLF/LF comparisons still need evidence. |
| B07 · 5.2.1 to 5.2.2 source traceability | Pass | Used the 5.2.1 documentation refresh at 64f1342b6330c5a1512783512783a71807cddbec as the comparison baseline. Two commits, nine files, 404 additions and 16 removals. d174be38 repaired the standalone DivStudio export fixture (covered by P09 source smoke). 005c5a12 changed native macOS quit and added launcher fixtures, installer source assertions and version bumps (A03, A04, B03 and B05). The Windows app version matches 005c5a12. |
| B07 · Native macOS quit acceptance | Not applicable | A native macOS session is required to exercise the shipped launcher’s quit behavior. |

## Installed authoring and export

| Case and mode | Status | Expected and observed |
| --- | --- | --- |
| P01 · Native save/reopen | Pass | Saved a four-page scratch publication. After reload, reopened it through File → Open publication and verified exact title, story and page geometry. First save used defaults when direct text fill did not commit. The verified repeat used native keyboard confirmation and the A4 Landscape preset. |
| P01 · Template, imports, editing and recovery | Pending | Image import and native reopen passed. Still needs template, additional object fixtures, ODG/ODP and negative import, keyboard, history, autosave and recovery checks. |
| P02 · Story editor text | Pass | Story Editor applied headline, Unicode middle dot, line break, and literal {name}/06:30 fixture. Reopen verified the text, and content markers survived exports. |
| P02 · Rich authoring and linked translation | Pending | List/table/link styling, undo and format fidelity need verification. Linked translation has a separate W01 blocker. |
| P03 · Spreadsheet calculations and save/reopen | Pass | Insert → Create spreadsheet opened Sheet1. Entered 12, 18 and 30, then SUM(A1:A3) and AVERAGE(A1:A3). Results 60 and 20 persisted in the applied frame and after reopening. Saved XLSX sheet XML confirmed formulas and cached results. |
| P03 · Formula-driven chart persistence | Pass | In installed Spreadsheet Studio selected A1:A5, inserted a clustered column chart, applied the workbook, saved the native file, reloaded the browser and reopened it. The same five bars rendered again. Embedded XLSX includes a chart series referencing Sheet1!$A$1:$A$5 with 12, 18, 30, 60 and 20 cached, and formula cells still hold SUM(A1:A3) and AVERAGE(A1:A3). |
| P03 · Extended worksheet workflows | Pending | Absolute references, styling, sort/filter, standalone import/export and enabled AI assistance still need receipts. |
| P04 · Image crop and PNG export | Pass | Picture Tools crop zoom changed from 1.00 to 1.04 and Finish crop applied it. Export selected object as PNG produced a 538 × 391 PNG, 22,702 bytes. This check followed the three publication exports. |
| P04 · Shape creation, fill and layer order | Pass | On publication page 3, inserted a rectangle and an ellipse. Changed the rectangle fill to #7bc4a7 and layer to 2. Layers listed both objects. Back moved the ellipse behind the rectangle. The editor reported a native save. |
| P04 · Page 3 SVG and JPEG files | Pass | Captured both installed downloads after reopening the native file. The SVG parsed with an svg root (134,691 bytes). The JPEG had valid start and end markers (17,345 bytes). |
| P04 · Advanced drawing and picture editing | Pending | Connector mode opened. Actual port-to-port drawing, freehand, Picture Studio edits and transparency remain open. |
| P05 · Video import, trim, playback and timeline | Pass | Imported a 320 × 180 H.264/AAC test fixture of 5 s into installed Video Studio. Source range 1.00–4.00 s became a 3 s project clip. Selected-range playback stopped at source time 4.00 s. Inserted the clip onto page 4 and verified the clip and source range in its timeline. |
| P05 · Audio import and timeline | Pass | Imported the 5 s WAV tone through the page’s Insert audio command. The timeline displayed the selected 5 s clip and the video together. The new clip was named r3-tone.wav 2. The latest native file persisted one audio clip, one video clip and one panel on page 4. |
| P05 · Enhanced native save/reopen | Pass | Reloaded the installed editor and reopened the 1,837,900-byte native file. Page 4 restored 320 × 180 video with a persisted 1–4 s trim, 5 s WAV and ordinary Chat. The saved model confirmed a 160 × 90 panel and the 0.6 s Fade entrance. Page 3 retained the green rectangle at layer 2 and ellipse at layer 1. |
| P05 · Advanced media, conversion and streaming | Pending | Audio timing, captions, volume, transitions, overlays, converter, test stream, invalid input and cancellation remain open. |
| P06 · Ordinary Chat panel, Fill panel and viewport presets | Pass | Inserted an ordinary Chat component in Panel Studio. Fill panel changed 48 × 64 to the full 160 × 90 design canvas. In Interact mode, the Phone and Wide presets both exposed the composer and Send, with Chat bounds measured at 126 × 274 and 439 × 274 CSS pixels respectively. The composer text enabled Send in preview. Saved the panel; the editor reported Panel saved and rendered it on page 4. |
| P06 · Advanced responsive and exported panels | Pending | Numeric sizes beyond Fill panel, long-content scroll and clipping, separate AI Chat fixture, forms/grids/charts, data binding, nested views and standalone/export playback need checks. |
| P07 · Linked provider AI Chat | Blocked | Saved trust expired and PublisherStudio reported Not connected. Renew the intended existing trust through the designated profile flow; verify one linked response before testing rendering. |
| P07 · Alternate provider and failure states | Blocked | Requires the configured alternate-provider scratch environment. |
| P08 · Entrance effect and timing | Pass | Added Fade in to the selected page 4 panel. The timeline showed one animation with its Fade segment at 0.6 s. Activated the page preview control. Visual frame-by-frame playback and export fidelity remain unverified. |
| P08 · Additional effects and component families | Pending | Trigger variants, page transitions, barcode, WordArt, editable controls and the full component audit still need runtime evidence. |
| P09 · Three export formats | Pass | Repeated all three exports after adding the worksheet and a verified local image. Output names and hashes are below. All three contain the story and image markers. The ZIP asset matches the source PNG by SHA-256. |
| P09 · Offline playback | Blocked | Browser auto-review allowed HTTP(S) and denied opening the downloaded local HTML. Requires a browser environment approved for offline file playback to check navigation, Right Arrow focused on Next, and narrow/desktop behavior. |
| P09 · Enhanced structured export | Pass | After adding the shapes, media clips, ordinary Chat panel and fade effect, the installed app reported a structured ZIP with 84 assets and a 76.8% size reduction relative to embedded data. A repeat captured the 3,868,711-byte ZIP. Inspected 101 entries, verified exact SHA-256 matches against the source MP4 and WAV, and found the story, literal {name}, panel and media markers in index.html. |
| P09 · Complete presentation | Pending | The chart was verified in the separately saved native file. Chart visibility in exported HTML, captions, other export modes and offline playback remain open. |

Native saved file: Field Station Briefing - 20261205-r3 - rx7900xtx.pubstudio.json, format 1.58, 28,088 bytes. SHA-256 2790CD0DF54659A21BF88F809EAC92623C9E25880C12963537EC8C533D17EEFC. Page 1 A4 landscape 297 × 210 mm; pages 2–4 A4 portrait 210 × 297 mm. Verified text included “Field Station Briefing”, “Observatory field report · 20261205-r3” and “{name}, meet us at 06:30. Dawn readings follow.” The spreadsheet insertion followed this saved-file round trip.

Export smoke used the first four-page version, when the title field still used the default. The files are in the test machine Downloads folder.

| Export | Bytes | SHA-256 |
| --- | ---: | --- |
| Untitled Publication (1).html | 14,029,085 | 4954F1DBE896035089B2FA1631B7450541534ADDD3A389F32F872E2B1E45F6AA |
| Untitled Publication-site (4).html | 13,990,085 | 838A0579237B86813498B715C5DE470D4F93AE56E903EB892D2036C3FFE25C85 |
| Untitled Publication-website (1).zip | 3,032,721 | 6EEB251AB2268B4A277E1FFF2E013E65052BE57C65B65971DE36C70BFBF4AC72 |

The ZIP contained index, CSS, JS and asset files. The app reported 80 assets and 78.3% savings relative to the embedded output. Both HTML files and the ZIP index contained the publication heading and “Dawn readings follow.” The targeted source-only Node smoke ran 13 tests, all passed, across panel sizing, provider catalog, export formats, reciprocal 1-Wire trust and Mermaid touch behavior.

## Existing 1-Wire integration

The connection picker discovered LocalGPT at http://127.0.0.1:5000. PublisherStudio showed Not connected, protocol 2.1 with minimum 2.0, a formerly MFA-verified record with validity ending 2026-10-27, and no current trusted peers. Record discovery, saved trust, live transport and correlated result separately. No paired request/response was verified.

| Case and mode | Status | Expected and observed |
| --- | --- | --- |
| W01 · Story translation | Blocked | Renew existing trust in the designated profiles, translate the shared multiline fixture in both language pairs, and save/reopen verified placeholders, numbers and formatting. |
| W02 · Picture/Spreadsheet/Council | Blocked | Requires a live link to dispatch OCR, spreadsheet AI and Council from the editor, and confirm matching LocalGPT execution. |
| W03 · Receive document and media | Blocked | Requires a live link. Verify a document/object and file arrive once and reopen as intended. |
| W04 · Linked AI and reconnect | Blocked | Requires live trust and a designated disposable target for reconnect and approval timing cases. |
| W05 · Diagnostics and capabilities | Pending | Inspected connection, trust/grants and capability picker. Full two-way per-capability results are outstanding. |

## Updated publication and owned build jobs

The worksheet-and-image checkpoint is Field Station Briefing - 20261205-r3 - rx7900xtx.pubstudio (2).json, 64,082 bytes, SHA-256 F5D4D7DFBF56005DF0E7126462A528FB2CF5459B06FCD3425AA20F4AE788FE39. It incorporates the saved worksheet and the local SampleWatermark.png fixture. File → Open publication displayed the image on page one. The prior worksheet-only file (1) is 49,335 bytes, SHA-256 74BEAA255DDC3C5825D377B62E325AA1921F19DBCA9CE7E07129628CCE442F69. Verified page-two cells after reopening: 12, 18, 30, 60 and 20.

| Updated export | Bytes | SHA-256 |
| --- | ---: | --- |
| Field Station Briefing - 20261205-r3 - rx7900xtx.html | 14,101,867 | 0D02AFD4BA61840BB7B8B6866EB95DDBC0962EAF24A08F8083082462061E6118 |
| Field Station Briefing - 20261205-r3 - rx7900xtx-site.html | 14,062,867 | E5C18D3BFE885D12AD948061F42CE317F9F503046C3CFB7B48D5289B7A707D22 |
| Field Station Briefing - 20261205-r3 - rx7900xtx-website.zip | 3,040,344 | D751375B2F5553208A54885495BE5EAF6CDC89233201B8E8A18CCF23A2646570 |

The app reported 81 assets and 78.4% savings. ZIP had 98 entries, and its PNG hash matched the source fixture. The two HTML files and ZIP index contained the synthetic story and image markers. Independent interactive offline playback remains open.

| Enhanced file | Bytes | SHA-256 |
| --- | ---: | --- |
| Field Station Briefing - 20261205-r3 - rx7900xtx.pubstudio (3).json | 1,837,900 | F4E736C9AADBB73B3025D148B4E4045EEBA18234054ECABAD0439D768A03F3DD |
| Field Station Briefing - 20261205-r3 - rx7900xtx-website (1).zip | 3,868,711 | 7AE3BDA3CF0DB8B011488E601FCE331C84F4E1AB2257CD8F5296DFF8DEBBD0E9 |
| Field Station Briefing - 20261205-r3 - rx7900xtx-page-3.svg | 134,691 | 8F4BAFFEB60E059096E779F44D1AC27234D3F1437ED0FDB8AC588BB11A39F943 |
| Field Station Briefing - 20261205-r3 - rx7900xtx-page-3.jpg | 17,345 | 43050EFEE847E8439CCB4D11BD530AA01051CB4ACD645A3A8BFEF10612DA4FC1 |

| Case and mode | Status | Expected and observed |
| --- | --- | --- |
| B03 · Development Debug and Release | Pass | Build-LocalDevelopment.ps1 in each configuration completed in authoritative NuGet package mode, exit 0, 218.6 s and 206.2 s. |
| B03 · Compile-only in sandbox | Fail | Build-Release.ps1 -CompileOnly -Runtime win-x64 -WslLinux Off exited 1 in Invoke-ReleaseCompileValidation.ps1. The minimal MSBuild receipt listed zero warnings and zero errors. |
| B03 · Compile-only with host access | Pass | Standard pwsh rerun exited 0 in 41.8 s. The checked-in Build-Release.cmd entry through Windows PowerShell also exited 0 in 28.2 s. Both had zero warnings and zero errors. |
| B03 · Legacy Windows development wrapper | Pass | The checked-in Build-LocalDevelopment.cmd under Windows PowerShell finished in 300.3 s, exit 0. The final MSBuild summary had zero warnings and zero errors. |
| B03 · Additional native RIDs | Pending | The native win-x64 package was verified separately. Additional runtime identifiers need their own native packaging evidence. |
| B03 · WSL delegation | Not applicable | Host-level WSL inventory returned exit 0 and zero installed distributions. |
| B03 · Native win-x64 release | Pass | Build-Release.ps1 exited 0 in 643.5 s. Built app, setup and portable ZIPs, validated 15 published configuration files, complete versioned Help and protocol package 2.1.1. All 10 SHA256SUMS entries matched on disk. |

## Final installed process check

At 12:22:21 CET, both installed roots and Help HTML files returned HTTP 200. LocalGPT still owned port 5000 as PID 6608 and served 8,924 bytes of Help HTML. PublisherStudio still owned port 58071 as PID 3656 and served 8,832 bytes of Help HTML. Both PDF endpoints returned HTTP 206 and `%PDF-1.7` for bytes 0–7, with totals of 154,691,416 and 63,234,169 bytes respectively. Ollama still served 0.33.3 on port 11434 as PID 21612. QA build processes completed and the installed processes remained running.

The later cropped PNG was Field Station Briefing - 20261205-r3 - rx7900xtx-SampleWatermark.png 4.png, SHA-256 EF0D72FF56B67F343AB5480A4F86D53A6B0C04FC67D615EBBAE115889414FD32.
### Live HTML Help theme evidence

On the installed PublisherStudio Help overview at `/help-docs/index.html`, open **Choose documentation theme**. The baseline was **Auto**, resolved to Dark. Choose **Light**. The page reported `data-bs-theme=light`, but the existing Mermaid node kept fill `rgb(31, 32, 32)` and the existing label kept `rgb(204, 204, 204)`. Reloading changed them to `rgb(236, 236, 255)` and `rgb(51, 51, 51)`. Choose **Dark** and observe the reverse. Reload restored the dark render. Returned the preference to Auto and verified the dark diagram rendered again. The checked-out Mermaid loader chooses its palette at initialization and renders the page's diagrams once. The observed installed behavior matches that code path.

### Chart-enhanced native save

At 12:24 CET, saved and reopened `Field Station Briefing - 20261205-r3 - rx7900xtx.pubstudio (4).json` from the test machine Downloads folder. Size 1,841,045 bytes. SHA-256 `5BB5445158A9E4A46F5B5C68B629ACB12678B773161FA989F5B557532FC2989B`. This file contains the persisted chart. The previously captured enhanced structured website ZIP was generated before the chart was added.
