# M1 Max acceptance · 20261202-r1

## Environment

- MacBook Pro (MacBookPro18,4), Apple M1 Max, 10 CPU cores, 24 GPU cores, 32 GB unified memory.
- macOS 27.2.1 (26B131), arm64, native RID `osx-arm64`. Microsoft Edge 158.0.4370.45.
- Starting free space 141 GiB on the repository volume and 290 GiB on the isolated checkout volume.
- .NET 10.0.404, MSBuild 18.9.15.53019, PowerShell 7.6.5, Node 24.20.0, Python 3.14.7.
- Both apps were running at the start of the session. Installed version agrees between each app's Help page and its `/Applications` bundle metadata. Startup timing, launcher invocation history, and binary build commit remain unverified.
- Run ID selected on this machine. Source bases are the locally available `origin/main` tips and await coordinator comparison. QA branches were created in isolated local clones because the primary repositories' Git metadata was read-only.

## Source and installed app

- QA branch `codex/qa/20261202-r1/m1max`. Source base `667843b7f117e058349e1167ec3f7a5cc897218b`. The installed PublisherStudio 5.1.2 uses loopback port 58071.
- Companion report on the same local QA branch in the [LocalGPT checkout](/private/tmp/localgpt-qa-20261202-r1/maintenance/validation/VALIDATION-20261202-r1-m1max.md).

## Case evidence

| Case | Mode | Status | UI steps and observed result |
| --- | --- | --- | --- |
| B05 | installed | Blocked | The already-running editor rendered the ribbon, starter page, rulers and properties pane in Edge. The installed arm64 executable and bundle version agree with Help, and the bundle passed strict deep signature verification outside the sandbox. A disposable profile is needed for native install/update, failure recovery and timed restart without affecting production data. |
| B06 | source + installed | Pending | Opened installed 5.1.2 HTML and PDF through Help. Source 5.1.3 Debug generated 809 source pages and a 2,814-page PDF. The Mermaid gate passed six desktop and narrow layouts. PDF p. 21 showed legible multiline labels inside boxes. The raw Mermaid negative fixture was rejected. Edge used batches of 75; dry memory thresholds are in the local evidence. Further PDF samples and cross-host coverage remain open. |
| P01 | installed | Pending | Created and named the synthetic publication through File → New publication. The existing recovered-work banner was left alone. Saved and reopened the native one-page fixture through the file picker. Set custom page dimensions to 320 × 180 mm and observed four pages at those dimensions. Remaining authoring and recovery fixtures are open. |
| P02 | installed | Pending | Opened DevExpress RichEdit, entered and selected the multiline fixture, used Story Editor → LocalGPT AI → Edit selection → Translate, and replaced the selection with the returned German proposal. The canvas showed the result. See the placeholder failure in W01. |
| P09 | installed | Pending | Reopened the saved four-page 320 × 180 mm publication, then exported interactive HTML, single-file website and a structured ZIP. Edge keyboard navigation reached 4/4 in the independent interactive HTML. Notes, cropped sign, imported sheet, AI Chat composer and two-second audio clip were visible and Edge reported playback. The ZIP export reported 80 assets. Drawing, chart/form, animation/link, video/captions, offline isolation, ZIP inspection and remaining formats are open. |
| W01 | installed | Fail | The German proposal came from `translategemma:27b` (Ollama) after the matching LocalGPT approval was consumed. The translation preserved meaning, number 12 and the line break, and changed `{name}` to `{Name}`. Replacing the selection and native save succeeded. |
| W04 | installed | Pending | Organic Plugins initially showed ‘Trusted peer saved · transport disconnected’. Manual Connect to the running LocalGPT loopback origin returned ‘Transport opened’ and ‘Connected and linked LocalGPT’, and W01 completed. Restart and recovery cases remain open. |
| B01 | source | Pass | Cold and warm package restores in the isolated checkout took 38.02 s and 1.28 s and exited 0 with dependencies reachable. A second cold restore with `--no-http-cache` from a Unicode-and-spaces path exited 0 in 34.33 s. The documented LocalGPT NuGet cache supplied the pinned WireProtocolVersion package. The first sandbox request returned NU1301 because NuGet DNS was unavailable. |
| B02 | source | Pass | Direct Debug and Release web project builds exited 0 in 3:21 and 3:04 with zero warnings and errors. The first regular-sandbox Debug build failed in npm asset provisioning because registry.npmjs.org could not resolve; network-enabled reruns used the normal build gates. |
| B03 | source | Pending | `Build-LocalDevelopment.ps1` passed Debug (3:56) and Release (5:03), including the installer console. `Build-Release.ps1 -CompileOnly` passed in 1:08. Native osx-arm64 packaging passed in 4:42 and produced signed PKG, DMG and TAR.GZ outputs. It used `-AllowUnsignedMacPackages` to skip notarization. Production notarization and other RID lanes remain open. |
| B04 | source | Pending | `Clean-Build.ps1 -WhatIf` predicted one removal. The held checkout lock rejected real cleanup. Removal succeeded after releasing the lock and repeated cleanup removed zero objects. Tracked, completed-release, feed and custom-release fixture paths survived. The maintained Release build from the cleaned scratch checkout passed in 3:44 with zero compiler warnings and errors, using the existing QA dependency cache. Interruption and recovery remain open. |
| B07 | source + installed | Pending | Installed version is 5.1.2, while the source baseline contains the 5.1.3 fixed-panel AI Chat change from `a77e9d15`. The `94a0fed3` Story Editor translation path was tested in W01. Full case mapping and installed-versus-Debug feature comparison remain open. |
| P03 | installed | Fail | Created a DevExpress workbook through Insert → Objects → Create spreadsheet. Multi-cell keyboard and paste entry did not persist during this test. Imported tab-delimited text through the Sheet picker and verified `12`, `18`, `30` in separate cells. Applying converted it to embedded XLSX. The first AutoSum attempt raised Formula Validation Failed, and no SUM `60` or AVERAGE `20` was verified. |
| P04 | installed | Pending | Imported the synthetic 720 × 400 transparent PNG, applied it as a layered picture, exercised the main editor crop zoom and observed its persisted image in independent HTML. Drawing, connector, undo/redo and image-format outputs remain open. |
| P05 | installed | Pending | A WAV with zero audio packets was accepted at zero duration. The valid four-second WAV imported; `Trim start` 1 and `Trim end` 3 produced a two-second timeline entry. Edge reported audio playing on slide 4 of the independent HTML and the native media slider advanced from the trim start. Converter, video, captions and streaming remain open. |
| P06 | installed | Pending | Added an AI Chat component to a panel and entered Interact mode. Its composer and Send control were reachable in the 390 × 844 phone preset. Saved the panel and observed its chat composer on standalone slide 3. Long-text scrolling, plain Chat, responsive layout matrix and source 5.1.3 comparison remain open. |
| P07 | installed | Pending | The connected AI Chat accepted `QA 20261202-r1: Reply with the word READY.` and displayed a processing status directing the user to LocalGPT. No completed reply and no matching approval were observed in the checked LocalGPT UI. Alternate-provider and exported-response cases remain open. |
| P08 | installed | Pending | Awaiting execution. |
| LM04 | installed | Pending | Awaiting execution. |
| W02 | installed | Pending | Picture Studio OCR returned editable text on retry after five-host model discovery. The spreadsheet Council reached LocalGPT but did not return a workbook. Other specialist actions remain open. |
| W03 | installed | Pending | Awaiting execution. |
| W05 | installed | Pending | Awaiting execution. |


| Subcase | Mode | Status | Evidence |
| --- | --- | --- | --- |
| P09 native round trip and interactive file playback | Installed | Pass | Reopened the four-page native revision. The independent file-origin HTML navigated through all four pages and Edge played the trimmed WAV. |
| P09 website and structured ZIP downloads | Installed | Pass | Both installed export commands completed. The standalone-site HTML is 15,029,429 bytes. The ZIP is 3,138,069 bytes and reported 80 assets. Offline and ZIP content validation remain open. |
| P05 invalid audio validation | Installed | Fail | A WAV with zero audio packets became a zero-duration timeline item without an actionable validation error. |
| W02 initial OCR | Installed | Fail | Picture Studio → LocalGPT AI → Recognize text sent the 720 × 400 synthetic sign to LocalGPT. The exact one-use approval (short ID `3e06d861`) was consumed. PublisherStudio reported that LocalGPT returned no OCR data. |
| W02 editable OCR retest | Installed | Pass | The matching exact one-use approval (short ID `c2b10743`) was consumed. Picture Studio reported `deepseek-ocr:3b` and returned `## OBSERVATORY OPENS 06:12` and `QA 20261202 · 12 samples`. Insert OCR text layer created a selectable layer with editable content. Apply layered inserted the image into the publication and the editor saved a new native revision. The response combined the first two sign lines and added the Markdown heading marker. |
| W02 spreadsheet Council delivery | Installed | Fail | PublisherStudio submitted `305daf62-15f2-4bda-97dc-7f24528b2a1b` with a synthetic SUM/AVERAGE workbook request. LocalGPT history `ac94040c2f0c487d953bbe4f56f61e40` showed the matching fixture, one selected route (`deepseek-ocr:3b` on RX 7900 XTX), and no substantive consensus. Four recorded prompt sizes were 18,467, 12,001, 12,007 and 11,999 tokens against the provider-reported 8,192-token limit. The spreadsheet editor kept showing submitted, with no workbook or actionable error. |

The companion LocalGPT report records a five-host benchmark and successful three-stage Council. That evidence comes from the M1 Max installation in Edge. The host roster's RX 7900 XTX endpoint is `192.168.178.68:11434`.

W01 input was the two-line synthetic fixture `The observatory opens at sunrise. Bring a warm jacket.` followed by `Bring 12 sample cards for {name}.` The returned lines were `Das Observatorium öffnet bei Sonnenaufgang. Bringen Sie eine warme Jacke mit.` and `Bringen Sie 12 Musterkarten für {Name} mit.`

## Local evidence

- Process executable `/Applications/PublisherStudio.app/Contents/Resources/app/PublisherStudio.Web` confirmed by `lsof` on the Edge port. Source base `667843b7f117e058349e1167ec3f7a5cc897218b`, installed evidence checkpoint `dd9d52cc6c5969c7083bbdbc5cc073bfb0919e4a`.
- Build, cleanup and layout receipts are under `/private/tmp/qa-evidence-20261202-r1/publisherstudio`.
- Debug handbook `PublisherStudio-5.1.3.pdf`, 63,218,926 bytes, SHA-256 `944876f2f48cf2ff36f90e26ea176241328f5a47e7380ee9dd8d5f3be477a192`. The handbook had 2,814 pages and no tagged PDF tree or outline reported by inspection.
- The synthetic native download `Field Station Briefing · 20261202-r1 · m1max.pubstudio (3).json` is 490,316 bytes. The separately opened HTML download `Field Station Briefing · 20261202-r1 · m1max (1).html` is 15,068,389 bytes. The OCR revision `Field Station Briefing · 20261202-r1 · m1max.pubstudio (4).json` is 549,316 bytes. The downloads are in Edge Downloads. macOS denied shell read access for hashing the earlier export files.
- Import fixture `readings.txt`, SHA-256 `f2e6c17238f6dd94ff85f56d0d6b26ef0c3caebc1a251b2fc1a540bd9f5ebcf4`. Image fixture `observatory-sign.png`, SHA-256 `3f00ff3d39143c90adb6bdf86ba2f1ca51663c0bc2f2929e1bb241fa81c5ccea`. WAV fixture `field-tone.wav`, SHA-256 `73fffcb369fa591f9ca245812a85ed9c47681a88820f94f7e70f51bdfbb72011`.

## Native packaging artifacts

These artifacts are local QA outputs. The build validated the PKG and DMG. Notarization was skipped for this test.

| File | Bytes | SHA-256 |
| --- | ---: | --- |
| `PublisherStudio-5.1.3-osx-arm64-full.pkg` | 193394943 | `2c4a2f51989cda1e8e07553f774a27fcd439ff9a9ad0e009cf7cca7f3b75ee23` |
| `PublisherStudio-5.1.3-osx-arm64-full.dmg` | 214714905 | `7a0bb1ae4858e6ca77cedaad4eb3b2cf29917dc78dcf873e1dca9e9c174ee4fe` |
| `PublisherStudio-5.1.3-osx-arm64-full.tar.gz` | 192595955 | `0bb8cc4171dced71063c11bae10aa2922cf7ab8b93ec196d664e905c1a0d89dc` |

## Status summary

5 Pass, 5 Fail, 1 Blocked, 17 Pending, 0 Not applicable case/mode rows.

Open or failed cases: B05, B06, P01, P02, P09, W01, W04, B03, B04, B07, P03, P04, P05, P06, P07, P08, LM04, W02, W03, W05, P05 invalid audio validation, W02 initial OCR, W02 spreadsheet Council delivery.
