# PublisherStudio 5.2.9 Windows installer follow-up

The Windows candidate built from merge `23065ce96400aa0f121fe8ddf0f1b245f6f42838` shipped the release-packaging helper introduced by upstream commit `4712bc52e20c4f6f4165a6cc03ff08baddc1b0d9`. Its source fingerprint is `a7b1fe7d21241bfe744c2e62a2c054851420e420311ad99f4d740f03f94f821c`. Codex tested the candidate on December 6, 2026. [Machine-readable results and original manifest bytes](qualification.json)

| Released file | Bytes | SHA-256 |
|---|---:|---|
| `SHA256SUMS.txt` | 1,303 | `37fafc0af8e4149cc1016f161e2a8a3dc95d0ef8048ae65ba00c002a6776d9b3` |
| `LocalGPT.ReleasePackaging.1.1.3.nupkg` | 992,829 | `75bd0193b121216617ad77fc395cd6d0bbbd393614fed3e4c6cb7499705a8440` |
| `LocalGPT.WireProtocolVersion.2.1.1.nupkg` | 24,614 | `35d0e94af398130e20e564cb9ac18ee162755adfc391bd18a943e7ffe6b546a2` |

The 15 files named in the manifest totaled 849,775,811 bytes. Each file matched its advertised digest. The helper package matched the bundled repository copy byte for byte. Its own `sha256` command, run from the released NuGet, independently reproduced all 15 checksum lines. The helper ordered the filenames differently. The receipt preserves the official CRLF manifest bytes as Base64.

## Build and repeat

From the PublisherStudio repository root, using the prepared 5.2.9 documentation and a provisioned offline package cache, the following command produced the candidate. The builder exited 0. The output bundle is under `artifacts/release-careful-chipmunk-23065ce9/5.2.9`.

```powershell
$env:RestoreSources = (Resolve-Path packages).Path
$env:NuGetAudit = 'false'
$env:NUGET_CERT_REVOCATION_MODE = 'offline'
$env:npm_config_offline = 'true'
$env:DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE = '1'
$env:DOTNET_PROCESSOR_COUNT = '2'
./Build-Release.ps1 -Runtime all -WslLinux Off -UseBundledWireProtocolPackage -DisableDocumentationToolProvisioning -PreparedDocumentationRoot (Resolve-Path 'src/PublisherStudio.Web/wwwroot/help-docs').Path -ReleaseOutputRoot (Join-Path (Get-Location) 'artifacts/release-careful-chipmunk-23065ce9')
```

The production completeness check accepted this directory. With the earlier candidate's own source fingerprint, it rejected the preserved earlier release directory, which omitted the helper. The regression for a missing helper, partial platform set, complete set and stale source passed in Windows PowerShell 5.1 and modern PowerShell. [Regression](../../../tests/static/Assert-ReleaseBundleCompleteness.ps1)

## Package and runtime checks

- All six application and setup ZIPs passed entry CRC, path, version, source fingerprint and embedded wire package checks. Their executable headers matched x64, x86 and ARM64. The x64 setup executable matched the standalone download byte for byte.
- All three application ZIPs contained the same 2,833-page PDF as the standalone download. Their documentation manifests each reported 791 API HTML pages.
- The x64 and x86 applications started from the released archive bytes in separate disposable Windows profiles. Each reported 5.2.9 from the expected executable and process, returned `Healthy`, served the home page and DocFX HTML with HTTP 200, and returned bytes 0–7 of the 77,422,790-byte PDF with HTTP 206. The x64 setup help command exited 0. Both QA listeners closed and the profiles were removed. The installed PublisherStudio 5.2.2 retained its original endpoint.
- Codex testing also ran the released x64 Setup against the released app and setup ZIPs in a disposable profile. A fresh install and a same-version update each exited 0. The installed app assembly and setup matched the archive and standalone download. After each action a new process served healthy, home and help responses, including an HTTP 206 range from the handbook. The update preserved the QA runtime marker. The listener closed and the user's existing installed endpoint retained identical bytes. [Installer and readback receipt](installer-runtime.json)

For the x64 installer check, set `USERPROFILE`, `LOCALAPPDATA`, `APPDATA`, `TEMP` and `TMP` to an isolated profile before starting setup. Verify in a new child process that `Environment.GetFolderPath` resolves the application folders inside that profile. Start from the release directory and run the two commands in order, starting and checking the installed app after each.

```powershell
./PublisherStudio.Setup.exe --install-publisherstudio --skip-ffmpeg --no-browser --publisherstudio-zip ./winx64.zip --publisherstudio-setup-zip ./setupwinx64.zip
./PublisherStudio.Setup.exe --update-publisherstudio --skip-ffmpeg --no-browser --publisherstudio-zip ./winx64.zip --publisherstudio-setup-zip ./setupwinx64.zip
```

## Upgrade from published 5.2.7

Codex testing checked the published Windows x64 app ZIP, Setup ZIP and standalone Setup against both the GitHub release digests and the 5.2.7 release manifest. The offline 5.2.7 install and the 5.2.9 update each exited 0 in the same disposable profile. Both installed app assemblies and Setup executables matched their corresponding release bytes. Each installed app served health, home and DocFX HTML with HTTP 200 and returned an HTTP 206 range from its bundled PDF. The update retained the QA runtime marker. The test listener closed and the original installed endpoint record matched its original bytes. [Published 5.2.7 release](https://github.com/Michi0403/BlazorPublisher/releases/tag/v527) · [Upgrade receipt](installer-upgrade-v527.json)

Native Windows ARM64 execution and macOS and Linux packaging remain open for this merge. This build used the Windows host's three default architectures with WSL disabled. The earlier paired receiver tests retain their original package identities. [Receiver evidence](../20261206-careful-chipmunk-receiver-restart/README.md)
