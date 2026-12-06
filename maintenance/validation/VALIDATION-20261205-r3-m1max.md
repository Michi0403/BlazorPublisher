# PublisherStudio installed acceptance on the M1 Max

Round `20261205-r3`, 5 December 2026, Europe/Berlin. MacBook Pro `MacBookPro18,4`, Apple M1 Max, 32 GB unified memory, macOS 27.2.1 (26B131), native `osx-arm64`, Microsoft Edge 158.0.4370.45.

PublisherStudio **5.2.2** on `http://127.0.0.1:58071`. The launcher announced native executable `/Applications/PublisherStudio.app/Contents/Resources/app/PublisherStudio.Web` and PID **25721** at 10:53:48. Read-only process inspection confirmed ownership. The installed source fingerprint was `f3ea3c4b72b2357b15080749e39a0b246827c770aee567ce9081f31899fadb58`. The separate QA Git base is `005c5a1297572d44c98189f77d39d9ac9f2d3da6`. See the [companion LocalGPT report](</private/tmp/QA 20261205-r3 LocalGPT/maintenance/validation/VALIDATION-20261205-r3-m1max.md>) on `codex/qa/20261205-r3/m1max`.

Application acceptance used the installed UI and read-only installed logs. The first inspection showed neither app listening. They were opened normally and the owner requested both remain running.

## Launcher and build checks

| Case and mode | Status | Expected and observed | Evidence or rerun |
| --- | --- | --- | --- |
| A01 installed launch, ribbon and final files | Pass | Launcher console, version and owned listener observed. Saved a scratch publication and reopened it through File → Open publication after Edge refresh. The opening showed the edited title, layered picture and four 16:9 pages. Readings values and trimmed audio still appeared on their pages. | 10:53 launcher and 11:41 installed UI. Bundle icon metadata `AppIcon`; installed HTML help footer showed 5.2.2. |
| A01 post-reboot launch and both themes | Blocked | The owner requested both apps remain running. The active installed ribbon and canvas rendered. | Revisit post-reboot and both app themes during the approved window. |
| A02 second launch | Pass | Opened the existing installed Finder icon again with the original instance running. Original tab remained usable. Owned web listener was still 25721 afterward. | Finder Applications and host listener inspection. |
| A03 Quit, endpoint release and relaunch | Blocked | The owner requested no app interruption. | Run normal Quit against the saved scratch publication and verify reopened profile and transport in the approved window. |
| A04 supplemental launcher and notarization simulation | Pass | The QA source baseline passed `pwsh -NoProfile -File tests/Test-MacLauncher.ps1` and `pwsh -NoProfile -File tests/Test-MacReleaseNotarization.ps1`. | The available 5.2.2 arm64 DMG passed `hdiutil verify` (exit 0). No live installed update was performed. |
| B01 supplemental cold and warm restore | Blocked | Cold restore returned NU1301 because sandbox DNS could not resolve the NuGet service index. Approval for a network retry was declined. | Restore again on the separately authorized build lane. |
| B02 source Debug and Release | Pending | No source compiler result was used for acceptance. | Run the project and supported solution configurations on the QA base. |
| B03 source scripts and packages | Pending | Production scripts were outside the clarified installed-UI lane. | Run on the native packaging host. |
| B04 clean, locking and rebuild | Pending | No cleanup or rebuild was done against the active working tree. | Use an isolated build checkout. |
| B05 installed update or repair | Pending | Native launch and ribbon served. No live repair/update session occurred. | Observe the user-run installer session with saved scratch data. |
| B06 installed HTML and PDF | Pass | Ribbon Help opened the generated HTML guide and the PDF book at the installed origin. | HTML footer identified PublisherStudio 5.2.2; Help reported 11,237 XML members. |
| B06 fresh docs build, PDF sizing and visual gates | Pending | Fresh build, long diagram labels and RAM-tier measurements are build-lane work. | Exercise both layout guards and the native browser PDF batch policy. |
| B07 source delta and older profiles | Pending | Source base and package fingerprint recorded. No older-schema disposable profile supplied. | Complete release delta and migration checks in designated environment. |

## Authoring and exports

| Case and mode | Status | Expected and observed | Evidence or rerun |
| --- | --- | --- | --- |
| P01 native scratch round trip | Pass | Created a blank publication with four 320 × 180 mm pages. Saved, refreshed the browser, and reopened the native publication containing the edited title, layered image, workbook, panels and audio. | File in the artifact list. Templates, ODG/ODP and interrupted autosave cases remain open. |
| P02 Story Editor | Pass | Opened the actual RichEdit canvas, selected the existing contents by keyboard line selection, edited the styled title and subtitle, applied, saved, and reopened. | Field Station Briefing and Observatory operations · 06:30 rendered after reopen. Translation is separately blocked under W01. |
| P03 spreadsheet execution | Pass | Created a DevExpress workbook through Insert → Objects → Create spreadsheet. Entered 12, 18 and 30 plus `=SUM(B2:B4)` and `=AVERAGE($B$2:$B$4)` directly in the editor and observed 60 and 20. Both appeared in the reopened publication and its interactive export. | Spreadsheet Studio canvas required activating each editor cell before typing. The data-object preview showed Sheet1 A1:B6, correct headers and numeric values. |
| P03 chart and data binding | Pending | Inserted a chart and reached Chart Studio. Its visible source remained Publication pages during the scratch binding attempt. | Verify a publication data object created from the workbook is selectable and bind Argument and Value, then check saved and exported data. |
| P04 drawing and layered image | Pass | Imported the 320 × 180 synthetic PNG. Picture Studio adjusted brightness, added a rectangle layer and applied layered output. Field Notes page contained two named shape layers, Observatory and Sensor. | Layered picture reopened and rendered in the exported title slide. Native crop, connector completion and all still export variants remain open. |
| P05 audio timeline | Pass | WAV inserted as a 6.05-second clip. Set start 0.5 and end 5.0. Timeline showed 4.5-second clip and advanced during playback. Reopened project and exported slide displayed audio and played to approximately 5.22 seconds source position before stopping. | Separate synthetic macOS voice fixture, used as input. This is PublisherStudio timeline and playback evidence. |
| P05 video editor | Pass | Imported a newly generated 320 × 180 H.264 MOV. The installed Video Studio reported 3.0 s, previewed the selected range, and applied a 0.3–2.4 s trim as a 2.1 s object on page four. | Synthetic fixture and the media-version native publication below. |
| P05 captions, converter and streaming | Pending | Browser capture permissions were not changed. Video captions, media conversion and selected-source streaming were not exercised. | Use the same synthetic MOV with a caption track in the approved test lane. |
| P06 ordinary Chat panel | Pass | Inserted a Panel Studio Chat, set numeric dimensions, sent a synthetic preview message, and verified the composer in normal layout and a 390 × 844 phone preset. Both distinct chat components appeared on the reopened page and in the revised presentation. | The preview-only message reset when switching preview viewport. Drag resizing, full alternate viewport geometry measurements and a long-scroll export case remain open. |
| P07 AI Chat unavailable state | Pass | Separate AI Chat panel accepted a scratch prompt and surfaced “LocalGPT Council could not reply. LocalGPT is not linked or Council execution is unavailable.” | No live provider success counted. Linked and expressly configured alternate provider cases remain open. |
| P08 animation sample | Pass | Assigned Pulse to the media object, set or observed On click, checked the 0.6-second effect entry and invoked Preview this step. | Barcode, WordArt, broader form/grid AI matrix and exported animation timing were not verified. |
| P09 HTML and website artifacts | Pass | Revised export downloaded as interactive HTML, single-file website and structured ZIP. Opened interactive export from a local file, checked next navigation, workbook 60/20, both chat composers, title picture and audio. Also opened the earlier single-file website from a local file and saw the title/image. | Revised ZIP feedback reported 82 assets. A PNG was downloaded and JPEG rendering was initiated. |
| P09 Right Arrow with Next focused | Pass | In the final standalone media HTML, clicked Previous from `4 / 4` to `3 / 4`, moved keyboard focus to Next, and pressed Right Arrow. The visible counter advanced to `4 / 4`. | The local file was open in Edge outside the editor. The video player on page four still reported that the media could not be played. |
| P09 default standalone MOV playback | Fail | The same MOV decoded in Video Studio. The default Preserve export produced a disabled player in Edge when opened from local disk, while the exported WAV played. Edge logged `NotSupportedError: The element has no supported sources` and missing `dxicons.woff2`, `dxicons.woff` and `dxicons.ttf`. | Media HTML below, slide 4. Repeat the default export, then exercise the offered codec conversion separately. |
| P09 WebM with source fallback | Fail | Set the offered WebM option and retained the default “Keep source video if conversion fails or is not smaller” setting. Export reported one warning. The distinct local `media (1).html` file still had a disabled player on page four. | The UI warning count was visible. The exact fallback reason was not shown in that result. |
| P09 WebM with source fallback disabled | Pass | Reopened the same native publication, selected WebM and turned off source fallback for a separate export. The player in local `media (2).html` was enabled, and its visible video timeline advanced from approximately 0.3 to 2.43 seconds on page four. | Distinct offline file in Edge. The default and fallback-enabled export failures remain open. |
| P09 complete reference presentation | Pending | Native sample incorporated title, image, two drawing layers, formulas, chat panels, audio and an animation. Linked translation, completed chart binding, captions and the entire export/playback matrix remain open. | Finish media and linked work in the installed app, rerender all exports, and test separately with browser-scoped offline connectivity and live provider configuration. |

## 1-Wire

| Case | Status | Expected and observed | Evidence or rerun |
| --- | --- | --- | --- |
| W01 Story Editor translation | Blocked | PublisherStudio showed “The saved 1-Wire trust has expired” and zero current trusted peers. | Restore reciprocal trust using the user's MFA session, then translate, save and reopen the multiline fixture. |
| W02 OCR, Spreadsheet AI and Council | Blocked | No authenticated link. | Retry each command after restoring the pairing. |
| W03 LocalGPT delivery and open | Blocked | No authenticated link. The local file picker and media imports were tested as separate UI actions. | Repeat real delivery and correlated receipt checks. |
| W04 AI Chat and reconnect | Blocked | Saved reconnect offered and clicked. UDP discovery reached the peer, but no authenticated transport opened. Disconnected AI Chat error was reproduced through Panel Studio. | Expiry confirmed in installed launcher log and Organic Plugins. Do not reset app identity to resume testing. |
| W05 capability exposure | Pending | Both apps' capability surfaces were opened. PublisherStudio showed the Organic Plugins page and discovery; this did not prove a linked action executed. | Record supported capabilities on both endpoints and correlate real operations after trust renewal. |

## Artifacts

The final files are in the current user's Downloads folder. Browser download confirmation and standalone opening supplied the evidence. macOS denied the shell read needed for byte counts and SHA-256, so checksums are unverified.

- `Field Station Briefing · 20261205-r3 · m1max · UI QA · media.pubstudio.json`
- `Field Station Briefing · 20261205-r3 · m1max · UI QA · media.html`
- `Field Station Briefing · 20261205-r3 · m1max · UI QA · media-site.html`
- `Field Station Briefing · 20261205-r3 · m1max · UI QA · media-website.zip` (export status reported 84 assets)

The preceding UI QA revision was reopened from the native file after browser refresh and confirmed the image, calculated values, panels, and audio. The media revision added the trimmed MOV and is saved and exported. PublisherStudio and LocalGPT retained their original listener PIDs at handoff. No pairing, identity, installer or app processes were restarted.

## Retest after the `main` pull · 5 December 2026

Compared `84131818` with the running PublisherStudio 5.2.2 and the [RTX 3060 round-three evidence](https://github.com/Michi0403/BlazorPublisher/blob/99971c5b/maintenance/validation/VALIDATION-20261205-r3-rtx3060.md). The installed bundle predates the merged print and video changes, although the source project still carries the 5.2.2 version number. The isolated `main` Release build passed with zero warnings and zero errors, including the documentation and PDF build. The seven document and HTML export regression checks passed.

| Finding | Current evidence and remaining check |
| --- | --- |
| P09 print pagination and editor chrome | `891a3ed6` supplies default and named sheet dimensions and removes editor wrappers from the print flow. RTX QA recorded four landscape sheets from the patched editor through Edge’s PDF destination. The installed Mac 5.2.2 generated a three-sheet preview for its one-page blank publication through File → Print / Save as PDF. Repeat on the built candidate with four populated pages, mixed orientations, the browser PDF destination, and the system print dialog. The RTX Windows system dialog’s forced portrait output remains open. |
| P09 offline video in HTML and website ZIP | `84131818` defaults to browser-compatible video and retains a successful WebM conversion for unsupported originals even when it is larger. The existing 5.2.2 default export still showed a disabled video timeline in Edge on page 4 of 4. Repeat native preview and offline playback for interactive HTML, single-file site and extracted ZIP, including explicit Preserve, source fallback and warning behavior. |
| DevExpress browser asset preparation | The first clean source build restored NuGet and completed `npm ci`, then failed resolving `devextreme@26.1.6` through a separate `npx` registry request. The network-enabled retry generated the license and completed the build. Fix branch `codex/fix/publisherstudio-locked-devextreme` commit `f53acb32` pins the same full DevExtreme package in `package-lock.json`. The official generator and browser payload use the restored package. With the npm cache warmed once, offline regeneration succeeded and `dx.all.js` and the generated public license matched the unmodified build byte-for-byte. The fix branch Release application build passed offline with zero warnings and zero errors, with documentation generation disabled for this second build. |

### Findings the merged changes leave open

| Finding | Required follow-up |
| --- | --- |
| P09 missing DevExtreme icon fonts in standalone exports | The video change does not alter icon-font embedding. Verify HTML and ZIP requests offline with icons visible in the editor and export, then check every referenced font resolves locally. |
| P03 and W02 AI workbook changes not present in the downloaded result | RTX QA saw a Finished outcome while workbook inspection showed the expected edit was missing. Check correlated receipt and browser read-back, then reopen the independent download and publication to confirm the cells, formula caches, filters and chart data. M1 Max chart binding remains unverified. |
| W01–W05 pairing, translation, OCR and delivery | M1 Max has expired reciprocal trust. RTX QA had authenticated transport and still observed wrong or doubly escaped translation, extra OCR markup, incomplete delivery, and reconnect gaps. Validate paired actions against exact text, placeholders, payloads and receipts. |
| P05–P09 wider media and presentation coverage | Captions, streaming, full exported animation and presentation sample coverage remain open. Print and video source changes do not cover those cases. |
| B03/B05 Windows package and installed lifetime | The shared LocalGPT PDFsharp license entry has a source fix and the archived license-byte guard passed. Signed production packaging, first launch, update and recovery still require their own platform runs. The current QA session kept both installed apps running. |

## Next-version review · PublisherStudio 5.2.4 at `888a415b`

The MacBook Neo used the same installed version and OS as the M1 Max. Their installed `publisherInterop.js` matches at SHA-256 `bf912fc1cbc321ee793681ef3b2e78e69def0b8aa442634ebb21a9a9d8a3a506`. Neo reproduced a trimmed **WebM** playback failure, while the M1 Max reproduced **MOV** failure and passed its forced WebM control. These are complementary input cases. Neo’s earlier reciprocal pairing and one-use text delivery worked, while the M1 Max and RX ledgers recorded expired trust. [Neo ledger](https://github.com/Michi0403/BlazorPublisher/blob/f90b3544/maintenance/validation/VALIDATION-20261205-r3-macbook-neo.md) · [RX 7900 XTX ledger](https://github.com/Michi0403/BlazorPublisher/blob/99491694/maintenance/validation/VALIDATION-20261205-r3-rx7900xtx.md)

| Area | Candidate evidence and remaining release check |
| --- | --- |
| Video export | `888a415b` adds a first-frame decode check for both the original and the converted candidate, addressing the Neo’s reported MIME-only fallthrough. The two new selector fixtures passed. Retest actual trimmed MOV and WebM, playback duration, audio, browser fallback warnings and cancellation in offline standalone HTML and extracted ZIP on both Macs. Verify missing DevExtreme icon fonts separately. |
| Workbooks and 1-Wire | `b51039f4` requires an explicit completion receipt, exposes failed/declined/unreported results and leaves the workbook change unverified until the author reviews and applies it. Retest with authenticated provider, requested cells, formulas, apply, save, reopen and independent downloaded workbook. Repeat Neo paragraph preservation, RTX escaping/format, OCR and reconnect across the same test pairs. |
| Licensed assets | Remote `origin/codex/fix/publisherstudio-locked-devextreme` contains `f53acb32`. Applied its delta to `888a415b` in an isolated candidate. The normal asset script restored and generated the licensed payload with npm forced offline and the cache populated. The `dx.all.js` and public license SHA-256 values matched the pre-fix build. The Release application build passed with zero warnings and zero errors, and all 53 JavaScript cases passed, including the two new decode fixtures. This candidate used the source branch change and skipped the separate documentation build. |
| Print, platform builds and mixed load | Retain the print fixture from RTX and verify the actual PDF and Windows system print paths with unique content per sheet. M1 Max reproduced the same MSBuild temporary-path splitting observed on Neo. The Neo’s incident also warrants a matched mixed workload with independent measurements for Codex, Edge, Ollama and each web host. PublisherStudio kept its listener during the reported Neo LocalGPT host loss. |

Use the source build and fixture results to prepare the candidate artifacts. Installed acceptance still needs fingerprinted packages on both Macs, the exact print/playback and authenticated workbook fixtures, and the peer and low-memory checks recorded in both device reports.

### Native packaging follow-up

The combined arm64 release job reached source fingerprinting after successful licensed asset generation and failed on the generated `node_modules/.bin/devextreme-bundler` link. Fix branch commit `c4c76e76` excludes restored `node_modules` from the source fingerprint. The existing guard now tests that generated dependency files do not affect the fingerprint and that a change to `package-lock.json` still invalidates it. The guard and a direct fingerprint of the original failing checkout passed. A local arm64 packaging retry for the combined candidate advanced past that stage. The installed 5.2.2 remains in use during the benchmark.

The packaging retry's installer compile preflight restore took 19.93 minutes and downloaded Windows and Linux packs for the macOS-only package. The preflight compiles a portable installer assembly. Fix branch commit `5b188882` makes its restore and compile target `net10.0` only. The existing target-specific native publishing step still owns its runtime restore. An isolated restore from cached NuGet packages took 218 ms, the compile passed in 1.46 seconds with zero warnings and zero errors, and the resulting assets file listed a single `net10.0` target and zero runtime pack downloads. The original native packaging retry continued with its original command and passed that step.

### Help PDF visual retest

The RX 7900 XTX team recorded two unsupported ornament characters that printed as boxes in the installed Help PDF. The newly built LocalGPT 8.3.2 cover reproduced the exact fault on the M1 Max. PublisherStudio's print styles used the same U+FF65 and U+FF9F pair. `codex/fix/pdf-cover-glyphs` commit `8cad0026` replaces them with a middle dot and degree sign in both ornaments. A one-page Edge PDF built from both apps' real modified CSS rendered all four ornaments correctly in Poppler. The in-progress native package predates this visual correction. Repeat complete generated Help PDF checks on both platforms after integrating the fix.

### Signed arm64 candidate · local package verification

The retry exited 0 and produced the Developer ID-signed 5.2.4 DMG, PKG and TAR.GZ for local testing. The DMG checksum, Installer-read PKG and independent app signature checks passed. The local packaging run skipped Apple notarization. The candidate combines `888a415b` with the licensed runtime and source-fingerprint changes `f53acb32` and `c4c76e76`. The final TAR.GZ retained the byte-identical public DevExtreme license and `dx.all.js`, and the expected 5.2.4 website export JavaScript. The release generated and validated a 2,816-page Help PDF. Its rendered cover also reproduced the four ornament boxes, as expected from the source used. The runtime-neutral installer preflight and glyph corrections are separate commits for the next build.

| Artifact | SHA-256 |
| --- | --- |
| `PublisherStudio-5.2.4-osx-arm64-full.dmg` | `fc912c4436b9a4811d40be23cea9f2c41f5186f843d6f830d68e72852543197b` |
| `PublisherStudio-5.2.4-osx-arm64-full.pkg` | `643f4dc2ebecaaa4a40276c7bfbd3d2813bfafb5cac03e7394b916f0ec63a51c` |
| `PublisherStudio-5.2.4-osx-arm64-full.tar.gz` | `89a78f135cc186ccb443d61fe05f09d73dbae21c474d7d225e08dd5bfcb9d07c` |

Candidate source fingerprint `b603467804bf2f3c61cd9054b5324c9ae5db2ce24f0a0e6821984744dae7074d`. Files are under `/private/tmp/publisherstudio-release-review-888a415b/native-artifacts`. Installed print, video and workbook candidate checks remain open. The original LocalGPT, PublisherStudio and Ollama PIDs 25590, 25721 and 25276 were still running after both builds.

## Main PC pull review · PublisherStudio 5.2.5

Reviewed `main` and `origin/main` at `bddfabef` against the previously built `888a415b` (5.2.4), the M1 Max fix branches and the MacBook Neo, RTX 3060 and RX 7900 XTX validation branches. The installed PublisherStudio remained at 5.2.2. The 5.2.5 checks ran from a separate clean source snapshot.

### Changes included in main

- The pull incorporates the six changed paths from `f53acb32` byte for byte and increments the app and installer to 5.2.5. The DevExtreme preparation script now uses the npm lockfile and official license tooling. In the clean snapshot, it restored the pinned DevExtreme 26.1.6 assets and regenerated the public runtime registration with npm offline. The `dx.all.js` and public license payload SHA-256 values matched the earlier signed candidate.
- The installed print layout, export video compatibility, first-frame decode and workbook receipt fixes remain in source in `891a3ed6`, `84131818`, `888a415b` and `b51039f4`. The app Release compile completed with zero warnings and errors, all 53 JavaScript cases passed, and 21 combined NUTS and authenticated-receipt checks with LocalGPT 8.3.4 passed. Documentation generation was disabled for the compile. The actual current-version native packaging and export acceptance still need to run.

### Reproduced release blocker

The current release cleanup recursively removes directories named `bin` under `src`, including `node_modules/devextreme/bin`. That leaves `node_modules/.bin/devextreme-bundler` dangling. I ran the exact 5.2.5 cleanup and source fingerprint functions on a disposable fixture with the real npm link and its target. The fingerprint succeeded before cleanup and failed afterward with a file-not-found error naming the generated link. The function from `c4c76e76` succeeded on the same post-cleanup fixture by excluding generated `node_modules` while keeping the lockfile in the fingerprint. That commit is absent from 5.2.5 main.

Bring in `c4c76e76` and scope the release cleanup to .NET outputs so it preserves the npm generator and bundler. Then run full native packaging from both a clean and a warmed npm checkout. Confirm the packaged runtime and export assets against the licensed inputs and verify offline icons in an exported document.

### Other missing fixes and open acceptance

- Runtime-neutral installer compile preflight `5b188882` is absent. The old macOS-only package retry spent 19.93 minutes restoring Windows and Linux runtime packs. The equivalent portable 5.2.5 preflight restored from the local cache in 189 ms, built with zero warnings and errors, and resolved only `net10.0` with zero runtime packs. The real per-target publish still needs its target runtime packs.
- Help PDF glyph correction `8cad0026` is absent. The source still contains the two unsupported characters that caused four boxes in the M1 Max candidate's rendered cover. The corrected cover passed the shared Edge/Poppler fixture. Committed docs and the packaged Pages index are still labeled 5.2.1. The pre-existing local documentation edits say 5.2.2 and were preserved. Generate and verify the 5.2.5 Pages and Help PDF from the release source.
- The shared build wrapper still needs the intermediate-path-with-spaces correction found on the M1 Max. Retest the normal release entry point with a spaced staging path after that fix.
- Repeat installed Mac and Windows acceptance for print page count and orientation, video in local HTML and ZIP exports including MOV and WebM, offline DevExtreme icons, workbook read-back, charts, and 1-Wire translation and link delivery. Prior installed failures on M1 Max, Neo and RTX require candidate evidence. The verified signed 5.2.4 test package predates the latest pull.

## Release roll-forward review · PublisherStudio 5.2.6

The shared remote and the Mac checkout agreed on `a806a2ed`. The pull integrates the release fingerprint in `b75149aa`, neutral installer preflight in `bd2bb9b1`, and portable PDF ornaments in `23c7f2bd`. The fingerprint and glyph implementations match the earlier suggested changes. The review used a clean 5.2.6 source snapshot and left the pre-existing documentation edits in the user's checkout in place.

### Confirmed fixes

- The latest fingerprint guard passed. Running the exact 5.2.6 cleanup and fingerprint on a real npm generator and bundler fixture produced the same fingerprint before and after the link was broken. This closes the fingerprint failure reproduced on 5.2.5. The native macOS build also passed that stage on a warmed npm checkout.
- The normal macOS release entry point used the neutral installer preflight and passed. The app Release build reported zero warnings and errors, all 53 JavaScript cases passed, and 21 shared NUTS and authenticated-delivery cases passed against the new app assemblies.
- From a clean source snapshot, the licensed preparation step restored DevExtreme 26.1.6 offline and generated the same SHA-256 values for the public registration and `dx.all.js` as the earlier candidate. The production export font helper resolved and embedded all three licensed icon font files from the prepared stylesheet. This checks the actual fonts and the helper. Complete offline playback from an installed export still needs a browser retest.
- The generated 5.2.6 Help cover rendered the dot and degree sign correctly in Poppler. The release generated and validated a 5.2.6 Pages archive from the candidate documentation. The committed Pages archive at `a806a2ed` still says 5.2.1.

### Findings for the next release

- Scope repository cleanup to .NET outputs. The exact 5.2.6 function still deleted `node_modules/devextreme/bin`, including the official `devextreme-license.js` generator and the bundler. The repaired fingerprint survives it, and current prepared vendor assets allowed the build to progress. A release must leave the restored dependency tools usable. Verify clean and warmed npm trees and confirm the licensed runtime hashes stay identical.
- Publish current Pages and Help from the release source, then verify the package on the target platform. Keep the private DevExpress credential on the build host and distribute the licensed runtime assets prepared by the official tooling.
- The final RX report `99491694` confirms its Windows baseline native save/reopen with media, verified ZIP media bytes and an isolated win-x64 package. It reports offline playback as blocked and reciprocal 1-Wire as disconnected. Those are 5.2.2 baseline results. Retest the 5.2.6 browser and Windows system print paths, the emitted offline MOV and WebM assets, chart and workbook save/reopen, and trusted delivery into the owning editor.
- Source additions in 5.2.6 leave the Neo's RichEdit reopen and German multiline issues and the RTX selected Council mismatch open for targeted retest. Use the same frozen fixtures and compare editor state with the exact authenticated request and save receipt. Carry forward the shared spaced-path build correction when it is available.

### Completed macOS arm64 candidate

The normal release entry point exited 0 on `a806a2ed`. The output is under `/private/tmp/publisherstudio-review-a806a2ed/native-artifacts/5.2.6`. All 10 entries in the artifact checksum manifest passed. Independent macOS checks verified the disk image checksum and Developer ID signature, and the Installer package's developer certificate and timestamp using the host trust context. This was the local-only packaging lane with Apple notarization disabled. The live installed app stayed on 5.2.2.

| Artifact | SHA-256 |
| --- | --- |
| DMG | `bcea0c929e43be47a9b1152d88432463c2dfc324900ebb07ef8494da6f6e2411` |
| PKG | `92664f8f7bcee52f337b221b04612772ed3312c6e453af6d1bf8dbc632616a41` |
| TAR.GZ | `21d9e303c5020e59eaee8d1ff47fba4e6625d49fc47b354929e733395426067e` |

The TAR.GZ held the exact licensed JavaScript and public registration digests and valid WOFF2, WOFF and TTF DevExtreme icon data. The normal release also left the npm license generator missing in the warmed source tree, confirming the fixture finding. The final 2,816-page Help PDF rendered the corrected cover. Poppler reported the printer's source cover as tagged and the final merged Help PDF as untagged. Preserve the document's accessibility structure through final assembly and validate the final output separately from HTML accessibility and visual layout.

### Installed macOS startup retest · 2026-12-06

The user installed and opened the signed 5.2.6 candidate. The launcher confirmed its source fingerprint `2143a43a17ba919304d4e3a6dc8611340fab38d960f7198fa806b4718ecfb25a`. The two observed new web host launches reached runtime identity without producing a ready endpoint. The active process stayed in an uninterruptible wait. All 273 main-thread samples were in macOS `sync()` at early ASP.NET Core startup, matching the companion LocalGPT stall. This is consistent with the .NET native configuration watcher performing a synchronous filesystem flush. The sampled process did not identify a particular mounted filesystem.

The shared .NET 10.0.15 polling fixture started and reloaded an edited JSON setting on this Mac while the installed hosts were stalled. PublisherStudio fix branch `codex/fix/macos-startup-file-watcher` commit `922abb77` sets the polling default in the packaged launcher and honors an explicit override. The launcher regression fixture verified propagation to its child, and the simulated notarization workflow passed. The change is separate from the installed candidate. The 5.2.6 editor, print, offline export and 1-Wire checks still require a live listener. No agent-initiated stop or restart was performed.

The supplied launcher excerpt ends with the 00:48 CET watchdog reporting that the new build failed to publish a healthy HTTP endpoint. This corroborates the observed startup failure. The failure occurred before the editor or integration features were available.
