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
| B04 · Preview, apply and repeat | Pass | Clean-Build.ps1 -WhatIf identified 797 items; apply removed 797; repeat removed zero. Custom protected output with its test marker and protocol feed survived; one overlapping root was skipped. |
| B04 · Locked file and interrupted cleanup | Pending | Needs protected scratch fixtures and a recorded recovery or lock receipt. |
| B05 · Existing installed app | Pass | Version, listener ownership, ribbon and canvas verified at the installed origin. |
| B05 · Install, upgrade, failure recovery | Blocked | Requires a designated installer session and scratch settings/data retention checks. |
| B06 · Help, HTML/PDF, layout | Pass | Installed Help opened 5.2.2 HTML and the embedded PDF viewer. Source preflight reported 813 HTML/789 API pages and six responsive layout checkpoints. Negative Mermaid fixture failed as expected; 16 exact and between-tier batch-policy checks matched. |
| B06 · Manual glyph, longest-label and platform checks | Pending | Individual rendered PDF labels and native macOS/Linux measurements still need separate evidence. |
| B07 · Release traceability | Pending | Installed hash matches QA base. The previous observed commit d174be382fdd4cd1d50d046fd4accd9af51513c8 repaired the standalone DivStudio test fixture. A complete case mapping needs the agreed PublisherStudio comparison baseline. |

## Installed authoring and export

| Case and mode | Status | Expected and observed |
| --- | --- | --- |
| P01 · Native save/reopen | Pass | Saved a four-page scratch publication. After reload, reopened it through File → Open publication and verified exact title, story and page geometry. First save used defaults when direct text fill did not commit. The verified repeat used native keyboard confirmation and the A4 Landscape preset. |
| P01 · Template, imports, editing and recovery | Pending | Image import and native reopen passed. Still needs template, additional object fixtures, ODG/ODP and negative import, keyboard, history, autosave and recovery checks. |
| P02 · Story editor text | Pass | Story Editor applied headline, Unicode middle dot, line break, and literal {name}/06:30 fixture. Reopen verified the text, and content markers survived exports. |
| P02 · Rich authoring and linked translation | Pending | List/table/link styling, undo and format fidelity need verification. Linked translation has a separate W01 blocker. |
| P03 · Spreadsheet calculations and save/reopen | Pass | Insert → Create spreadsheet opened Sheet1. Entered 12, 18 and 30, then SUM(A1:A3) and AVERAGE(A1:A3). Results 60 and 20 persisted in the applied frame and after reopening. Saved XLSX sheet XML confirmed formulas and cached results. |
| P03 · Extended worksheet workflows | Pending | Absolute references, styling, charts, sort/filter, standalone import/export and enabled AI assistance still need receipts. |
| P04 · Image crop and PNG export | Pass | Picture Tools crop zoom changed from 1.00 to 1.04 and Finish crop applied it. Export selected object as PNG produced a 538 × 391 PNG, 22,702 bytes. This check followed the three publication exports. |
| P04 · Drawing and advanced picture editing | Pending | Drawing/layers, Picture Studio edits, transparent formats, JPG and SVG still need coverage. |
| P05 · Media studios and streaming | Pending | No image/audio/video trim, caption, playback, conversion or streaming receipt. |
| P06 · Chat and responsive panels | Pending | Source tests cover panel fill/regressions. Installed panel layouts, editable height, scroll and composer need separate canvas/preview/export evidence. |
| P07 · Linked provider AI Chat | Blocked | Saved trust expired and PublisherStudio reported Not connected. Renew the intended existing trust through the designated profile flow; verify one linked response before testing rendering. |
| P07 · Alternate provider and failure states | Blocked | Requires the configured alternate-provider scratch environment. |
| P08 · Effects and component families | Pending | Effects, timing, barcode, WordArt and editable controls need runtime evidence. |
| P09 · Three export formats | Pass | Repeated all three exports after adding the worksheet and a verified local image. Output names and hashes are below. All three contain the story and image markers. The ZIP asset matches the source PNG by SHA-256. |
| P09 · Offline playback | Blocked | Browser auto-review allowed HTTP(S) and denied opening the downloaded local HTML. Requires a browser environment approved for offline file playback to check navigation, Right Arrow focused on Next, and narrow/desktop behavior. |
| P09 · Complete presentation | Pending | Drawing, calculated chart, interactive panel, media/captions and other export modes still need verification. |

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

The latest native file is Field Station Briefing - 20261205-r3 - rx7900xtx.pubstudio (2).json, 64,082 bytes, SHA-256 F5D4D7DFBF56005DF0E7126462A528FB2CF5459B06FCD3425AA20F4AE788FE39. It incorporates the saved worksheet and the local SampleWatermark.png fixture. File → Open publication displayed the image on page one. The prior worksheet-only file (1) is 49,335 bytes, SHA-256 74BEAA255DDC3C5825D377B62E325AA1921F19DBCA9CE7E07129628CCE442F69. Verified page-two cells after reopening: 12, 18, 30, 60 and 20.

| Updated export | Bytes | SHA-256 |
| --- | ---: | --- |
| Field Station Briefing - 20261205-r3 - rx7900xtx.html | 14,101,867 | 0D02AFD4BA61840BB7B8B6866EB95DDBC0962EAF24A08F8083082462061E6118 |
| Field Station Briefing - 20261205-r3 - rx7900xtx-site.html | 14,062,867 | E5C18D3BFE885D12AD948061F42CE317F9F503046C3CFB7B48D5289B7A707D22 |
| Field Station Briefing - 20261205-r3 - rx7900xtx-website.zip | 3,040,344 | D751375B2F5553208A54885495BE5EAF6CDC89233201B8E8A18CCF23A2646570 |

The app reported 81 assets and 78.4% savings. ZIP had 98 entries, and its PNG hash matched the source fixture. The two HTML files and ZIP index contained the synthetic story and image markers. Independent interactive offline playback remains open.

| Case and mode | Status | Expected and observed |
| --- | --- | --- |
| B03 · Development Debug and Release | Pass | Build-LocalDevelopment.ps1 in each configuration completed in authoritative NuGet package mode, exit 0, 218.6 s and 206.2 s. |
| B03 · Compile-only | Fail | Build-Release.ps1 -CompileOnly -Runtime win-x64 -WslLinux Off exited 1 in Invoke-ReleaseCompileValidation.ps1. MSBuild reported zero warnings and zero errors, with no underlying diagnostic in its minimal log. Retain the successful direct solution compile as a separate outcome. |
| B03 · Legacy wrappers and additional targets | Pending | Supported .cmd invocations, other native OS targets and WSL delegation need separate execution evidence. |
| B03 · Native win-x64 release | Pass | Build-Release.ps1 exited 0 in 643.5 s. Built app, setup and portable ZIPs, validated 15 published configuration files, complete versioned Help and protocol package 2.1.1. All 10 SHA256SUMS entries matched on disk. |

## Final installed process check

At 11:35 CET both apps returned HTTP 200 on their original loopback ports. LocalGPT still owned port 5000 as PID 6608. PublisherStudio still owned port 58071 as PID 3656. Ollama still served version 0.33.3 on port 11434 as PID 21612.

The later cropped PNG was Field Station Briefing - 20261205-r3 - rx7900xtx-SampleWatermark.png 4.png, SHA-256 EF0D72FF56B67F343AB5480A4F86D53A6B0C04FC67D615EBBAE115889414FD32.
