# PublisherStudio 5.4.2 on Steam Deck

Testing Codex with user permission • 28 December 2026 • Development acceptance remains open.

## Test environment

- Valve Jupiter, AMD Custom APU 0405, SteamOS 3.9.10 build 20261217.1, x86-64. KDE Wayland reported 1280 × 800 at scale 1 on an 800 × 1280 60 Hz panel. Steam, PipeWire, PulseAudio compatibility, WirePlumber, the desktop portal and KDE portal were active. Gamescope was installed. No physical input was synthesized.
- About 14.5 GiB system memory. The amdgpu device reported 1 GiB VRAM and 8 GiB GTT. Budget against shared memory, without summing these numbers. Roughly 770 GiB free after provisioning.
- Existing main checkouts. LocalGPT 9.2.0 `184492abc6f545a73f32899211feeeb58a4d0c1b` and PublisherStudio 5.4.2 `6144b57dbd872461a9afd1b0866f889ff9bc8e3d`. Wire protocol 2.1.1 and release packaging helper 1.1.3. Earlier runs are labeled separately.
- User-installed SDK 10.0.405, .NET and ASP.NET Core 10.0.16, PowerShell 7.6.11. The documentation cache provided DocFX 2.78.5, Node 22.23.2 and Chromium headless shell 145. Both repositories used the existing shared LocalGPT build cache, a single ignored QA directory per checkout and the current developer profile. Do not copy a database, create a substitute profile or expose credentials.
- Desktop Mode tests used the in-app browser with mouse and keyboard commands. A browser viewport override checks layout only. No dock, touch keyboard state, pen, language switch, accessibility scaling or physical input equivalence was established. The counts below are for named scenarios. A complete inventory of all reachable controls, states and input methods is still missing.

## Reproduction and build results

Build LocalGPT first in its existing checkout. Use that checkout for both the dependency cache and PublisherStudio's shared contracts. Open a shell with the SDK, PowerShell and user tools on PATH. Set the cache and browser paths to the configured build storage. The final runs used the platform browser lookup, with no executable override. The standard Chromium binary timed out during initial print trials. The installed headless shell completed the workload.

```powershell
$env:FUTURE2_DOCUMENTATION_BROWSER_PDF_CHUNK_PAGES = '32'
pwsh -NoLogo -NoProfile -File ./Build-LocalDevelopment.ps1 -LocalGptRepository (Resolve-Path ../LocalGPT).Path
pwsh -NoLogo -NoProfile -File ./build/Test-StorageFolders.ps1
pwsh -NoLogo -NoProfile -File ./build/Assert-CrossPlatformBoundaries.ps1
pwsh -NoLogo -NoProfile -File ./build/Assert-OneWireArchitecture.ps1
pwsh -NoLogo -NoProfile -File ./build/Assert-PowerShellCompatibility.ps1
pwsh -NoLogo -NoProfile -File ./build/Assert-Flatpak.ps1
pwsh -NoLogo -NoProfile -File ./build/Test-PublicationNumbers.ps1
node tests/controller-wheel.cjs
node tests/media-playhead.cjs
pwsh -NoLogo -NoProfile -File ./build/Assert-InstallerWorkflow.ps1
pwsh -NoLogo -NoProfile -File ./build/Assert-OneWireIdentityPersistence.ps1
pwsh -NoLogo -NoProfile -File ./build/Assert-OneWireReadyNotifications.ps1
pwsh -NoLogo -NoProfile -File ./build/Assert-ReciprocalOneWireTrustUI.ps1
pwsh -NoLogo -NoProfile -File ./build/Assert-OneWireTrafficFile.ps1
$env:TMPDIR = (Resolve-Path ./artifacts/qa).Path
pwsh -NoLogo -NoProfile -File ./tests/static/Assert-ReleaseBundleCompleteness.ps1
```

The full development build passed in 828.24 seconds. Peak process RSS was 1,554,392 KiB. A previous 1,601.42 second run on 3674c76a included waiting for the shared documentation lock. DocFX metadata could not resolve System.Formats.Nrbf 10.0.0.0. The subsequent DocFX site generation reported zero warnings and errors. The final web DLL matched the one used for the last Video Studio check, SHA-256 `8b554c7691e880e5a8c484e826724fbde57e4d501304154bf8aa1e14afbae5bf`.

The HTML check counted 832 pages including 808 API pages. Printing 828 source pages in 26 batches and merging with front matter produced a PDF with 2,910 page dictionaries and 62,990,910 bytes, SHA-256 `e828b666541196a6c7c728f4e9052015f6bf5f659e15141655da02c6a1dee348`. The standalone checks above passed. The bundle check used complete, partial and stale-source fixtures. The installer workflow check includes installed runtime ownership. The standalone traffic guard failed on 3674c76a because Setup still declared 5.4.1. The installer and web project now declare 5.4.2 and the development build runs that guard. The version reader also passed zero, invalid, duplicate and single valid declaration cases. NativeDelivery requires an isolated installation and was excluded.

Compare elapsed times only under similar contention and cache conditions. The tool reports peak process RSS. Total memory across child processes was not measured. Both QA directories were empty after cleanup with 769 GiB available. The builds regenerated the tracked Pages ZIPs. These local generated files were left unstaged. The reports and their links were added after the tested product revisions.

## Editor interaction checks

The owner approved first use of the default XDG PublisherStudio folder. Check `Configuration/path-layout.json`, any overridden paths and the runtime address before connecting. Storage matched the requested permanent root.

| Control or scenario | Outcome | State |
| --- | --- | --- |
| File → Storage | Return opened the storage view. Escape returned focus to File with the worksheet value intact. | Passed |
| Insert → Charts and data | Created a DevExtreme Cartesian bar chart from the eight-row quarterly sample. The initial exported configuration mistakenly used Quarter as both argument and measure. | Failed on 7f72c1ff |
| Second page → Spreadsheet Studio | Edited A1 in the ASP.NET Core spreadsheet and applied the value to the frame. | Passed on 7f72c1ff |
| Interactive presentation as HTML | The first download was 14,633,476 bytes. Thirteen inline scripts parsed. The frame contained the test value in a table on Sheet1. The website preview is static and live data references the local host. | Passed for export, failed for initial chart mapping |
| Controls popup | Browser reported no gamepad. F8 changed the mode and clicking Switch mode changed it back. The lower control required scrolling. The owner reported only the trackpad working in the original browser test. | Passed for keyboard and pointer on 962e65da, failed for original device buttons |
| Story editor | Double-clicked the original text frame, focused RichEdit, appended a numeric marker with the keyboard and applied to the frame. Undo restored the text, redo restored the marker, and a final undo returned the original page. | Passed on 962e65da |
| Single-file website | Downloaded 14,319,051 bytes with the edited text and 13 parsable inline scripts. The original h1 became a paragraph after the DOCX round-trip. | Passed for content, failed for heading semantics |
| 1-Wire Security and trust | Created the identity via the UI. Local discovery detected LocalGPT. The attempted connection lacked reciprocal trust. | Blocked |

The in-app browser tested 1280 × 800, 1280 × 720 and a narrow 639 × 619 layout. The application document did not overflow horizontally in these checks. Direct navigation to a downloaded local HTML file was blocked by the browser. Download, structure and script parsing establish no runtime playback or interactivity guarantee. A clean license display during the observed edits does not establish licensing on other installations.

### Corrected presentation on 3674c76a43b0a3df7304e07c7cc1ad0bf07ef878

Desktop Mode used the in-app browser at 1280 × 800. The following ten controls or shared variants were exercised in a mixed pointer and keyboard session, 10/10 in this subset. Touch-only, physical gamepad and Gaming Mode runs covered 0/10 each. Separate pointer-only and keyboard-only runs remain open. No count for the entire editor is inferred.

| Control or shared variant | Expected outcome and observation | State |
| --- | --- | --- |
| Insert → Charts and data → Bar / line chart | Quarterly Sales selected Quarter as the argument and Revenue as the numeric measure. | Passed |
| Apply chart | Four different bars were visible. SVG heights were 134, 191, 215 and 264. | Passed |
| Insert → New page | Created page two with the chart preserved. The page icon lacked an accessible name. | Passed for insertion, failed for accessible naming |
| Objects → Create spreadsheet | Opened the DevExpress ASP.NET Core spreadsheet inside its frame. | Passed |
| Worksheet cell editor | Entered Robin, Finch and Total in A1–A3, then 3, 5 and `=SUM(B1:B2)` in B1–B3 using the keyboard. B3 displayed 8. | Passed |
| Download workbook | The XLSX passed ZIP integrity. Worksheet XML stored `SUM(B1:B2)` and the cached value 8. | Passed |
| Apply to frame | The six visible cell values were present in order on page two. | Passed |
| File → Interactive presentation as HTML | The editor opened its own presentation export. | Passed |
| Export HTML | All 13 inline scripts parsed. The DevExtreme chart bundle, eight data rows, Quarter argument, Revenue measure and Sheet1 table with all six cells were present. Revenue totals per quarter were 73, 104, 117 and 144. | Passed for structure, blocked for direct browser playback |
| File → Save publication | The editable publication contained two pages. | Passed |

The spreadsheet export contains a rendered table. Workbook calculation and editing were verified in the studio and the downloaded XLSX retains the formula. The HTML was inspected without executing scripts. The browser did not permit opening the downloaded local file. Test page navigation, responsive chart rendering, tooltip interaction and the offline table in Edge before acceptance.

| Output | Bytes | SHA-256 |
| --- | ---: | --- |
| Interactive HTML | 14,667,817 | `43e010b22f97d39d1b1cc7384e8f028e0b81f22813e9b10ce5f22630d6e65c0a` |
| XLSX | 5,270 | `a3fd84b016285d9b7a1f14c23237ac840d3957b29d80d7096f269ec435c77373` |
| Editable publication | 22,303 | `1514413387834a64d718bcaf700c949e93870f948132008b15cbd5ccb3e04b6e` |

### Reproduce the chart regression

Run `pwsh -NoProfile -File ./build/Test-PublicationNumbers.ps1` after the development build. In the editor insert a bar chart with the default Quarterly Sales data. Check Quarter is text and Revenue is numeric. Add a page, create a spreadsheet, edit A1 and apply it. Export the interactive HTML from File. Inspect the base64 JSON in the chart's `data-ps-visual-config` attribute. Verify eight rows, Quarter as the argument and Revenue in the measure list. Confirm the second page contains the text in a table cell. Avoid collecting data credentials or private publication contents. Existing charts with an intentional or pre-existing field choice require manual review.

## Media

- SteamOS host FFmpeg 8.1.2 encoded synthetic MP4 with H.264 and AAC, and WebM with VP9 and Opus. The executable needed host libraries absent in the development shell. The profile-local Linux FFmpeg 9.0.2 decoded all 48 frames from each host encode and separately encoded and transcoded the same two formats. No system package changes.
- The converter identified the profile tool. The browser file chooser did not complete. A synthetic five-second WebM submitted to PublisherStudio's own conversion API returned MP4 with 120 decoded frames, 370,651 bytes and HTTP 206 for a 64-byte range matching the download. Fourteen presets reported available. The synthetic job was removed through the application.
- On 3674c76a, the conversion API accepted a new five-second synthetic 480 × 270 VP9 and Opus WebM. The H.264 and AAC MP4 was 333,053 bytes. All 120 frames decoded, and the 64-byte HTTP 206 response matched. Fourteen presets were available. In File → Media Converter Studio, open the completed job in Video Studio. Play selected range advanced the video from 0.423 to 0.919 seconds and ended at 5.0. Replay and Pause stopped at 0.500. The separate Playhead text stayed at 0:00.0, which led to the preview fix on 6144b57d. Cancel preserved the worksheet and total. Removing just this job through the API returned 204 and its output directory was gone.
- **Passed on 6144b57d** at an observed 1280 × 720 CSS viewport. Repeated the 333,053-byte conversion, 206 range response and 120-frame decode. In the actual Video Studio, the paused media element at 0.258 seconds showed 0:00.3 on both the playhead label and marker. Play selected range restarted the clip. At 4.106 seconds both showed 0:04.1. Cancel returned to the editor without a logged warning or error. The verified synthetic job was deleted through the API with 204 and its output directory was gone. The focused Node check also covers speed, offsets, clipping and minute and hour rollover.
- **Blocked** after restarting the web app. The in-app browser file picker did not complete when reopening the saved publication. The editor started with an untitled publication. The previously saved editable file, HTML and workbook all retained the hashes above. Reopen from File in Edge to verify the round trip. No claim is made for persistence of the open page through a server restart.
- Still open are microphone and camera capture, consent-based per-application audio, global shortcut integration, third-party player selection, image manipulation, video export, removable media and codec fallback in an installed sandbox.

## PDF measurement

For a repeatable comparison, use the same 32 ordered API inputs starting at zero-based index 100 in the generated site. Call the existing HTML print preparation and browser PDF functions in `build/Build-Documentation.ps1` without front matter. Print consecutive groups of the chosen size with the cached headless shell. Join each run with the existing `pdf-merge` helper. This was one trial per size, before the ordered-list optimization. Input counts differ from the final number of physical PDF pages.

| Source pages per batch | Batches | Prepare and print | Merge | PDF pages | Bytes |
| ---: | ---: | ---: | ---: | ---: | ---: |
| 8 | 4 | 33.49 s | 0.69 s | 100 | 2,367,135 |
| 16 | 2 | 16.98 s | 0.74 s | 99 | 2,192,261 |
| 32 | 1 | 9.98 s | 1.01 s | 99 | 2,092,122 |

**Use 32 input pages per batch on this Deck.** Set `$env:FUTURE2_DOCUMENTATION_BROWSER_PDF_CHUNK_PAGES = '32'` for the build shell. Keep 16 as a fallback and 8 for tighter memory budgets. The machine defaults are unchanged. This trial establishes a working size. The upper limit is unknown. Page breaks varied with batching. Structural and size checks do not prove every printed page is visually correct.

## Distribution status

| Route | State | Evidence |
| --- | --- | --- |
| Developer web app and installer | Built only for installer | Developer app ran on the permanent host profile. No release install. User KDE launcher and process checks passed. Cold start from the menu is untested. |
| Native Flatpak | Passed for metadata, untested for packages | Flatpak 1.18.4 initialized and finished empty x86-64 metadata with Freedesktop Platform 25.08. The SDK and flatpak-builder are absent. Host, shell syntax, desktop file and offline AppStream checks passed. AppStream reports no content rating. arm64 metadata validated statically. |
| TAR.GZ and DEB | Untested | Required by existing Linux release logic. No production artifacts created. |
| RPM | Passed for builder discovery, packages untested | Private rpmbuild 6.0.1 reported x86_64 Linux in both the development shell and SteamOS. Build scripts select x86_64 or aarch64. The RPM spec, dependencies, desktop integration and installation still require testing. |
| AppImage | Passed for builder startup, packages untested | Host FUSE mounted appimagetool build 370. The development shell could not find a working fusermount. Setting `APPIMAGE_EXTRACT_AND_RUN=1` for the process worked there. No container fallback used. |
| Arch, Snap, Nix, APK, Gentoo, XBPS | Untested | No new package, store submission or distribution-level acceptance. |
| Windows, macOS, arm64, other Linux distributions | Untested | Only parser and platform boundary tests ran on this Deck. |

Run `pwsh -NoProfile -File ./build/Assert-Flatpak.ps1` for the package lists and resume key. See the [native Flatpak recipe](../../build/flatpak/README.md) for permissions, install, repair, update, rollback and removal. Requested Flatpak, RPM and AppImage names are checked before accepting a resumed release. Test a real package only after an authorized build on verified main. Confirm the host storage report before allowing the first sandbox launch. Verify browser and portal handoff, exit, update and removal. No signing, push, submission or publishing was performed.

### Builder prerequisites on this Deck

- Add the user bin directory to the build shell PATH. Use `Get-Command pwsh, dotnet, rpmbuild, appimagetool, flatpak` and check tool versions before packaging. The OS base remained unchanged. Local developer launchers prefer Edge and also offer Firefox. Use the existing host profile and stop any other instance before testing an installed package.
- The [upstream appimagetool](https://github.com/AppImage/appimagetool/releases/tag/continuous) x86-64 asset at git revision 11d54c9 had SHA-256 `e8c1169c4af66c3184d7ee110713d4be04befe671fa358e2c1591ee840553b03`. Check the digest for the actual release before running an asset. The continuous release can change. Direct host execution avoids a temporary extraction. The fallback left a 36 MiB directory in QA, which was removed after inspection.
- The user-local rpmbuild wrapper restricts its library and macro paths to that process. The builder, helper scripts and library files came from Arch extra rpm-tools 6.0.1-2, rpm-sequoia 1.10.3-1, nettle3 3.10.2-2 and lua 5.5.1-1, checked against the installed package index SHA-256 values. No package install transaction or global loader adjustment was needed. Check `rpmbuild --showrc` and `rpmbuild --eval '%{_target_cpu} %{_target_os}'` on each builder.
- The SteamOS host has makepkg, Podman and a FUSE device. dpkg-deb was absent. Use the project's .NET packaging helper for DEB creation and inspect on a Debian-family host. Native Fedora, openSUSE, Ubuntu, Mint, Arch and Manjaro installation remain untested.

### Controller check in Edge

SteamOS exposed a virtual Xbox 360 pad with readable joystick and event nodes. Edge and Firefox Flatpaks both reported device access. No input stream was read and permissions were unchanged. In a focused app, choose a Steam Input gamepad layout, release the buttons, then press and release one face button. Check the [controller shortcuts](../../docs/index.md#controller-shortcuts). Tap Menu for context. Hold it for at least 360 ms and point up for mode or down for a button swap. Test Escape, loss of focus and reconnection. In PublisherStudio, open **Controls** to distinguish a gamepad event from a keyboard or pointer event. A detected virtual device alone does not establish that the browser received any buttons.

## Remaining hardware and cross-app checks

1. Use a Steam shortcut, check the loopback address and compare the path report with the established host profile. Check Gaming Mode with Steam Input both on and off, a second controller, a touchscreen and Steam + X. Repeat after suspend, restart and network change. Do not treat a mouse event from the trackpad as gamepad support.
2. Enroll each local identity privately using its own authenticator. Review public tickets in both directions. Check deny, expiry and revoke before granting specific actions. Repeat browser pairing on the phone with verified HTTPS and a fingerprint comparison.
3. Dictate a workbook request on the phone. Inspect approval handling on an occupied page, verify a new sheet with two rows and total 8, then open the returned XLSX on the original phone. Check late delivery and denial to other browsers. Cross-machine trust, remote jobs, collection, signing, uploading and applying updates remain unverified.

## Controller and presentation follow-up · 28 December 2026

Testing Codex with user permission used the permanent Deck profile and local main. Product revision `ab7ee0e292f3371e61fb2f6976cc36f4652daa0b` includes the editor changes in `4ea5b2b48b91b71cb5d1074dfb28002d18b1bb4a`. This section updates the earlier permission, playback and build results. The validation note was added after the build.

- The full PowerShell development build passed in 1,579.09 seconds including contention for the shared documentation stage. Peak process RSS was 1,539,264 KiB. Web and Setup both reported 5.4.2.0. With 32 inputs per batch, 828 source pages produced 2,912 PDF page dictionaries and 63,002,690 bytes, SHA-256 `39680d666787be35b73a64a331b8acd1b04c97a6479bec08f2530354e90a52a6`. Use 32 on this Deck and fall back to 16 if memory is tight.
- The standalone PowerShell checks above passed, including storage, number interpretation in three cultures, platform boundaries, PowerShell compatibility, Flatpak metadata, installer workflow and the 1-Wire checks. `tests/static/Assert-ReleaseBundleCompleteness.ps1` passed complete, partial and stale fixture checks. The JavaScript diagnostics manifest covered 18 files. Run `node tests/controller-wheel.cjs`, `node tests/controller-actions.cjs`, `node tests/presentation-controls.cjs` and `node tests/media-playhead.cjs` for the passing event and timing tests.
- With permission, the user-level Edge Flatpak received read-only access to `/run/udev` as described in [Microsoft's Steam Deck instructions](https://support.microsoft.com/en-gb/edge/xbox-cloud-gaming-in-microsoft-edge-with-steam-deck). The owner then reported controller response. The updated UI was checked in the in-app browser with keyboard and pointer input. Direct Edge automation and physical button tests of the new code were unavailable. See [Valve's Steam Input guidance](https://partner.steamgames.com/doc/features/steam_controller/getting_started_for_devs).
- At 1008 × 650 the rebuilt cursor menu displayed **Y Ribbon**. It closed and focused Home. Moving right and down selected Insert, Media, Text and the canvas. Going up reversed the route without triggering an insert or changing the selection. The same navigation code also traversed all seven tabs, returned to Help and View and showed an inset focus ring. A physical mouse mapping cannot identify the original trigger. A pointer press displayed the 36 px non-intercepting paw and cleared it. Simulated frames verified the physical RT and swapped labels, one pulse per press and cancellation. The editor tests included selecting, duplicating, changing the layer order, undoing both edits and clearing selection. A recovery prompt for the untitled test was left intact.
- The two-page export identified above was served unmodified on loopback with external requests blocked. In the in-app browser at 1280 × 800 the four chart bars had different heights. Q4 highlighted on hover, but no numeric tooltip appeared. The sample chart overlaps the existing default heading and rule. Page two showed Robin 3, Finch 5 and Total 8. Previous and next worked with arrow keys at 1008 × 650. There were no browser warnings or errors in this check. The worksheet in HTML is a static table.
- A separate one-page export made from the new build parsed all 13 inline scripts. It had four named 44 × 44 px controls, 18 px between the page and toolbar at 1280 × 800 and 1008 × 650, and no horizontal overflow at 320 × 560. Enter preserved focus on Replay. The blank test export was removed after hash verification. The two-page original remains unchanged and predates the new player. Physical presentation navigation and reopening the editable sample in Edge are still pending.
- No release package was installed, signed, pushed or published. The generated Pages archive was left unstaged.

## Controller follow-up and final development build

Testing Codex with user permission used the existing local main checkout and permanent SteamOS profile. These results update the earlier shortcut descriptions.

- PublisherStudio 5.4.2 product revision `fb14d72d07ff121301462697893e45ba1fcc1156` passed the PowerShell development build with the installer in 730.91 s. Peak process RSS was 1,477,880 KiB. DocFX passed with zero warnings and errors. The preflight covered 832 HTML files including 808 API pages. With 32 inputs per batch, 828 source pages and front matter produced 2,912 PDF pages, 63,004,344 bytes, SHA-256 `d5882cace31038e2d411d9c984dc55de66af30ec127618cc53204e3ff58639ae`. A previous run at `13fc45cd` took 1,023.72 s including time waiting for the shared documentation stage.
- Storage, publication numbers in three cultures, platform boundaries, Flatpak metadata, installer workflow, InteractiveServer boundaries, transient UI state, reciprocal 1-Wire trust, identity, traffic and approval checks passed. The incomplete, stale and complete bundle checks used fixture names and contents only. No packages were distributed.
- The maintained controller and presentation scripts passed deterministic checks, including Linux hat axes, swaps, modality, repeated popup transitions, ribbon geometry, pointer handoff, action badges and disconnect. JavaScript diagnostics covered 18 files. See `node tests/controller-wheel.cjs`, `node tests/controller-actions.cjs`, `node tests/media-playhead.cjs` and `node tests/presentation-controls.cjs`.
- In the live in-app browser, Controls opened Actions by pointer. F8 toggled direct and cursor control. Shift+F7 entered the ribbon. After the Insert tab settled, Down traversed Media, Text and the canvas. Up returned along the same route. No new object was inserted. The active-tab change can briefly precede rendering of its new commands. R3 cycled through Canvas, Navigation wheel and Actions before returning to Ribbon. The wheel badge changed immediately. The 1008 × 650 menu fit without horizontal overflow or undersized action buttons.
- The separate read-only RichEdit used for approved RTF and HTML conversions no longer loads on an idle editor page. Its iframe was absent after startup. An approved peer conversion, cancellation during a live conversion and post-export focus recovery are unverified. The public website export described above is a different workflow.
- **Open input issue.** After initially working, a browser tab intermittently stopped responding to F9, the wheel, Tab and ordinary clicks, including before opening any popup. Reload restored input temporarily. Removing the idle RichEdit did not eliminate this behavior. The in-app browser offered no physical gamepad. Verify the sustained behavior separately in Edge, with Steam Input mapped to both native gamepad and keyboard controls. The recovery banner remained untouched.
- **License issue.** DevExtreme 26.2.3 showed W0020 for a 26.1 key. The vendor CLI generated the same runtime file as the one currently in use. The normal Linux file location was present and build overrides were absent. Install a matching key following the [DevExpress instructions](https://docs.devexpress.com/GeneralInformation/405494/trial-register/set-up-your-dev-express-license-key) before distribution. The build now detects a newer default Linux license file. The temporary comparison output was removed.
- The test used the application on loopback. GitHub CLI access was verified for both repositories. No push, signature, release upload or production replacement occurred. The generated Pages archive remains unstaged.
