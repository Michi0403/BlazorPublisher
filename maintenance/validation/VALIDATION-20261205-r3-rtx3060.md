# PublisherStudio acceptance on RTX 3060, 20261205-r3

Installed PublisherStudio 5.2.2+005c5a1297572d44c98189f77d39d9ac9f2d3da6, port 58071, PID 18424. Windows x64 build 26300, RTX 3060 with 12 GiB VRAM and 15.79 GiB system memory. Installed evidence is from the in-app browser and the owner’s saved print output where identified. Source evidence is from the isolated `codex/qa/20261205-r3/rtx3060` checkout. See the [companion LocalGPT report](../../../LocalGPT/maintenance/validation/VALIDATION-20261205-r3-rtx3060.md).

2 Pass · 3 Fail · 9 Blocked · 0 Not applicable · 11 Pending. Counts include submodes and checks shared by both reports.

| Case or mode | Result | Observation and remaining verification |
| --- | --- | --- |
| A01 | Blocked | Both original listeners returned HTTP 200 again at the end of the installed smoke. Reboot and cold first-launch require the owner’s session. LocalGPT artifact download/reopen at both boundaries is open. PublisherStudio reopened the scratch publication. |
| A02 | Pending | Observed the original installed process and endpoint. Duplicate launcher activation and single-instance focus were not exercised. |
| A03 | Blocked | Normal Quit and relaunch require the owner’s session. |
| A04 | Pending | pwsh passed installer workflow and runtime ownership gates. PowerShell 5.1 shell sandbox denied direct execution. Native launcher smoke remains open. |
| P01 | Fail | Saved and reopened a four-page A4 landscape publication. The displayed title reverted to Untitled Publication in the file and after reopen. Other editing and import branches remain open. |
| P02 | Pending | RichEdit Story Editor opened, and Apply to frame returned control. Styled text round trip and translated output remain open. |
| P03 | Pending | Workbook formula, chart, sort/filter and reopen fixture not completed. |
| P04 | Pending | PNG, JPEG and SVG paths produced valid files. Draw, crop, layering and undo fixture not completed. |
| P05 | Pending | Video preview opened. Browser requested capture source; preview was cancelled. Audio/video trim, conversion and stream fixtures remain open. |
| P06 | Pending | Source panel/layout tests passed. Installed responsive panel authoring and phone/desktop artifact geometry remain open. |
| P07 | Blocked | LocalGPT link unavailable for installed AI Chat. Alternate-provider coverage requires a configured QA profile. |
| P08 | Pending | DevExpress form contracts validated by targeted Node tests. Page effects, animation, data tools and remaining ribbon families remain open. |
| P09 | Fail | Native JSON, PNG, JPEG, SVG, four-page PNG ZIP, interactive HTML and structured website ZIP were verified. The installed PDF had portrait sheets, sideways landscape content, and an editor notification on three pages. The patched editor passed the Edge Save as PDF retest below. Microsoft Print to PDF preserved the corrected page order and still printed sideways with Portrait selected. Single-file website, video and offline checks remain open. |
| B01 | Pass | Cold and warm native restores passed in 37 s and 2 s in an independent QA package cache. .NET SDK 10.0.404, MSBuild 18.9.15.53019, pwsh 7.6.9, Node 26.13.1 and npm 12.0.1. |
| B02 | Pending | The malformed NuGet blocked the original builds. With the corrected package, Debug and Release compiled for the app project and solution, and both Debug targets and the Release app project completed with documentation. The full Release solution documentation run remains open. |
| B03 | Fail | PowerShell 5.1 Debug development and pwsh Release development exited 1. PowerShell 5.1 win-x64 CompileOnly exited 0. pwsh win-x64 production release exited 1. Mocked macOS notarization passed in both engines. WSL is unavailable. |
| B04 | Pass | Preview and two real cleanup runs passed using a disposable fixture repository. The first run removed two generated paths and preserved tracked input and a custom release root. The second removed zero. The active build checkout received a preview only. |
| B05 | Blocked | Installed Help, ribbon and editor started at the expected origin. Owner-window installer, update and fallback are open. |
| B06 | Pending | Installed HTML and XML Help opened. PDF served as 63,234,169 bytes. Chunk recovery passed. Fresh HTML/PDF layout matrix remains open. |
| B07 | Pending | PublisherStudio baseline delta reviewed at summary level. Full traceability, older schema, and interrupted-build matrix remain open. |
| W01 | Blocked | Story Editor opened. No authenticated 1-Wire link for translation. |
| W02 | Blocked | No authenticated link for OCR, spreadsheet assistance, or a joined Council. |
| W03 | Blocked | No authenticated link for document or media delivery and read-back. |
| W04 | Blocked | PublisherStudio offered Reconnect. Cancel returned to the editor. LocalGPT showed 0 saved peers. Live authenticated transport and a correlated result were not observed. |
| W05 | Blocked | LocalGPT DX and 1-Wire Diagnostics opened. No authenticated cross-app capability round trip. |

## Confirmed publication print regression

The owner saved the native Print output using Microsoft Print to PDF. All four sheets were reported as A4 portrait. Three included the editor’s Video export cancelled notification. The visible page content appeared sideways on sheet 3. Inspection of the saved QA publication confirmed four 297 × 210 mm pages, with two objects on the first page and zero objects on the remaining three. The shipped print change `c0d35b91` is co-authored by Codex.

The QA patch isolates the publication’s print flow from editor chrome and viewport wrappers, sets the first sheet as the default output size, and lets the named sheet definitions paginate the remaining pages. A scripted Edge check of the old CSS printed editor UI. With the new CSS, all four pages had the intended dimensions and top and bottom text appeared on the correct page in both the all-landscape and mixed-orientation fixture. The installed build still needs a retest after the patch is deployed.

The patched Release editor reopened the saved native publication in an isolated profile. Its File → Print / Save as PDF command opened Edge print preview. Edge’s built-in PDF destination automatically selected the publication orientation and saved four A4 landscape sheets. The first held both objects and upright selectable text. No editor overlays appeared. Pages 2–4 were empty in the source. All four sheets were visually checked. The result is in the adjacent `PublisherStudio-artifacts/Field Station Briefing - browser preview default orientation QA.pdf`. The QA print patch is commit `b2fb467b`.

The owner saved a second PDF from the same patched Release editor through the Windows system dialog with Microsoft Print to PDF and Portrait selected. The four A4 portrait sheets held the content on sheet 1 with no editor notification or chrome. Sheet 1 was sideways. That orientation failed the proof. Edge’s built-in Save as PDF produced the verified result above.

## Evidence

The adjacent QA folder contains `PublisherStudio-native-build.log`, `PublisherStudio-native-scripts.log`, `PublisherStudio-package-fix-builds.log`, `PublisherStudio-installed-help.pdf`, and `PublisherStudio-artifacts`. PublisherStudio Help reported 5.2.2. The installed app still answered with the original PID 18424. The full Node suite passed 51 of 51 after the print change. The suite, cleanup fixture, and patched Release build receipts are `PublisherStudio-node-suite.log`, `PublisherStudio-cleanup-fixture.log`, and `PublisherStudio-print-source-build.log`. The static AI-assist check independently hit a PowerShell StrictMode error when its null comparison output was read as an object with a Count property. The separate Debug and Release compile receipts are `PublisherStudio-compile-matrix.log`.
