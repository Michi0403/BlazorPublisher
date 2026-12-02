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
| B05 | installed | Pending | Already-running web editor rendered the ribbon, starter page, rulers and properties pane in Edge. Bundle version agrees. Native install, update and timed startup remain open. |
| B06 | installed | Pending | Help showed HTML and PDF ready. Opened the shipped HTML documentation (5.1.2 displayed) and the PDF viewer from Help. Fresh builds and layout gates remain open. |
| P01 | installed | Pending | Created and named a synthetic publication from File → New publication. The existing recovered-work banner was left alone. Native save completed. Full round trip and import tests remain open. |
| P02 | installed | Pending | Opened DevExpress RichEdit, entered and selected the multiline fixture, used Story Editor → LocalGPT AI → Edit selection → Translate, and replaced the selection with the returned German proposal. The canvas showed the result. See the placeholder failure in W01. |
| P09 | installed | Pending | Created Field Station Briefing · 20261202-r1 · m1max and downloaded the native publication. Remaining pages, previews and exports are open. |
| W01 | installed | Fail | The German proposal came from `translategemma:27b` (Ollama) after the matching LocalGPT approval was consumed. The translation preserved meaning, number 12 and the line break, and changed `{name}` to `{Name}`. Replacing the selection and native save succeeded. |
| W04 | installed | Pending | Organic Plugins initially showed ‘Trusted peer saved · transport disconnected’. Manual Connect to the running LocalGPT loopback origin returned ‘Transport opened’ and ‘Connected and linked LocalGPT’, and W01 completed. Restart and recovery cases remain open. |
| B01 | source | Pending | Awaiting execution. |
| B02 | source | Pending | Awaiting execution. |
| B03 | source | Pending | Awaiting execution. |
| B04 | source | Pending | Awaiting execution. |
| B07 | source | Pending | Awaiting execution. |
| P03 | installed | Pending | Awaiting execution. |
| P04 | installed | Pending | Awaiting execution. |
| P05 | installed | Pending | Awaiting execution. |
| P06 | installed | Pending | Awaiting execution. |
| P07 | installed | Pending | Awaiting execution. |
| P08 | installed | Pending | Awaiting execution. |
| LM04 | installed | Pending | Awaiting execution. |
| W02 | installed | Pending | Awaiting execution. |
| W03 | installed | Pending | Awaiting execution. |
| W05 | installed | Pending | Awaiting execution. |

W01 input was the two-line synthetic fixture `The observatory opens at sunrise. Bring a warm jacket.` followed by `Bring 12 sample cards for {name}.` The returned lines were `Das Observatorium öffnet bei Sonnenaufgang. Bringen Sie eine warme Jacke mit.` and `Bringen Sie 12 Musterkarten für {Name} mit.`
