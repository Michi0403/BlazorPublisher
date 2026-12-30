# PublisherStudio 5.4.3 · Sheepish Sandpiper

[Published release](https://github.com/Michi0403/BlazorPublisher/releases/tag/v543) · [Maintenance changes](maintenance/changelogs/CHANGELOG-v5.4.3.md)

Make FFmpeg installation an explicit choice and include third-party notices in the installers.

## PublisherStudio 5.4.2 · Modest Marmoset

[Published release](https://github.com/Michi0403/BlazorPublisher/releases/tag/v542) · [Maintenance changes](maintenance/changelogs/CHANGELOG-v5.4.2.md)

Prepare per-user installation on SteamOS and verify shared folder locations. See the [native Linux Flatpak recipe](build/flatpak/README.md) for the opt-in packaging checks.

### Shared 1-Wire release package

Build LocalGPT first. A successful release writes the checked `LocalGPT.WireProtocolVersion.2.1.1.nupkg` to the version folder and to `packages/release` in the LocalGPT checkout. This handoff survives development builds. PublisherStudio finds it through `-LocalGptRepository`, `LOCALGPT_REPOSITORY` or the sibling LocalGPT checkout.

For coordinated Windows, macOS and Linux builds, transfer that file once and read its SHA-256 from the trusted LocalGPT `SHA256SUMS.txt`. Add both arguments to each host's release command. PowerShell example for a fresh output root on a receiving host

```powershell
$wire = Read-Host 'Path to the LocalGPT 1-Wire NuGet package'
$pin = Read-Host 'SHA-256 from the LocalGPT release manifest'
./Build-Release.ps1 -Runtime all -ReleaseOutputRoot ./artifacts/release/coordinated -WireProtocolPackagePath $wire -WireProtocolPackageSha256 $pin
```

WSL receives the parent package and digest automatically. Each release verifies NuGet's restored archive and the published DLL, checks the portable app and setup ZIPs where produced, and binds build resumption to those bytes. Choose a new release root for a different package. Run `pwsh -NoProfile -File ./build/Assert-WireProtocolPackage.ps1` for offline regression checks.

For an offline PublisherStudio release, place the transferred file in `packages` and use `-UseBundledWireProtocolPackage -WireProtocolPackageSha256 $pin`. An unrelated cached package with the same version cannot replace the selected input.

### Linux x64 and ARM64 builds and Mac handoff

The default Mac build includes macOS, Windows and Linux. Run `./Build-Release.ps1 -Runtime all -SkipLinux` on macOS to delegate Linux to a separate builder. On Windows this also skips WSL. Use separate output roots for different target sets. Explicit runtime selections and required Linux steps conflict with this switch.

Use the same PublisherStudio commit on each builder and pass both 1-Wire package arguments shown above. Keep the two checksum manifests separate until the inventories have been reconciled.

Run on the Deck from the same reviewed main commit as the Mac, after the local development build. Keep the existing Mac signing and notarization workflow on macOS. Use an empty release root for a new revision.

```powershell
pwsh -NoProfile -File ./Build-Release.ps1 -Runtime linux-x64 -IncludeFlatpak -RequireOptionalNativePackages -ReleaseOutputRoot ./artifacts/release -LocalGptRepository ../LocalGPT
```

Every new DEB needs native `dpkg-deb` to repack the validated payload. Install `dpkg` in the Linux builder or use Homebrew `dpkg` on macOS. On Windows prefer the WSL Linux builder. The shared 1.1.3 tool supplies the metadata and launcher checks. Its intermediate PAX archive is unsuitable for installation.

For both architectures in one version folder, install the two Freedesktop runtimes as described in the [Flatpak recipe](build/flatpak/README.md). Run this command on x86_64 Linux with a fresh output root.

```powershell
pwsh -NoProfile -File ./Build-Release.ps1 -Runtime all -IncludeFlatpak -RequireOptionalNativePackages -ArchPackage Require -LinuxPackageTests Require -ReleaseOutputRoot ./artifacts/release/linux -LocalGptRepository ../LocalGPT
```

Use `-Runtime linux-arm64` to build only that target. Use separate output roots for separate invocations. Verify the manifest in `artifacts/release/linux/5.4.2` for the combined run. Inspect each architecture separately before handoff.

On Linux, `-ArchPackage Auto` adds pacman archives on a non-root builder with makepkg, fakeroot, bsdtar, pacman and zstd. Install Arch's base-devel group in the development distribution. Runtime dependencies are resolved on the target. Review makepkg's standard `.BUILDINFO` for builder paths and package inventory before publication. Keep the SteamOS base unchanged.

For repeatable install checks cache the official images using rootless Podman on the host. Refresh deliberately before releases. The script uses `distrobox-host-exec` for host Podman when available. Ensure release paths are shared at the same absolute location.

```sh
podman pull docker.io/library/debian:trixie-slim
podman pull docker.io/library/ubuntu:24.04
podman pull registry.fedoraproject.org/fedora:44
podman pull docker.io/library/archlinux:latest
```

On fresh and resumed Linux bundles, `-LinuxPackageTests Auto` checks available formats and reports missing prerequisites. Use `Require` for all four distributions. Use `Off` on either setting to opt out. Each disposable container receives one read-only package. Native checks download dependencies from the distribution, install, compare the launcher binary with the ZIP, check runtime linkage and uninstall. Cross-target checks run offline and verify package metadata and the ZIP's ELF header. Test native installation and application startup separately on a matching CPU. The checks never launch the apps or mount a profile. Rerun a single target with `pwsh -NoProfile -File ./build/Test-LinuxPackages.ps1 -VersionDirectory ./artifacts/release/linux/5.4.2 -Runtime linux-x64`.

The strict build requires the application ZIP, setup ZIP, tar.gz, DEB, RPM, AppImage and Flatpak. Check `sha256sum --check SHA256SUMS.txt` inside `artifacts/release/5.4.2`. Record the commit, runtime and version alongside the checksums. Compare the release tag with that commit and review the existing GitHub asset names and digests before proposing missing Linux files. Preserve Mac signatures and shared files. Reconcile checksums with the release owner. A build does not authorize an upload or replacement.

## PublisherStudio 5.4.1 · Shy Shrew

[Published release](https://github.com/Michi0403/BlazorPublisher/releases/tag/v541) · [Maintenance changes](maintenance/changelogs/CHANGELOG-v5.4.1.md)

Browse user files, generated media, exports and logs from the File menu without closing the publication.

## PublisherStudio 5.4.0 · Meek Mink

[Published release](https://github.com/Michi0403/BlazorPublisher/releases/tag/v540) · [Maintenance changes](maintenance/changelogs/CHANGELOG-v5.4.0.md)

Place approved documents on a new page when the selected page has no safe space. Preserve existing content and return the workbook to the requesting client.

## PublisherStudio 5.3.9 · Startled Stoat

[Published release](https://github.com/Michi0403/BlazorPublisher/releases/tag/v539) · [Maintenance changes](maintenance/changelogs/CHANGELOG-v5.3.9.md)

### Public downloads

Check the shared LocalGPT website catalog during every GitHub upload. Keep public links on the latest published installers during draft review. After publication, update the PublisherStudio entry with `build/Sync-PublicSiteRelease.ps1` in the LocalGPT checkout. Deploy the shared site once and run its `-VerifyLive` check before reporting release completion.

## PublisherStudio 5.3.8 · Mumbling Mole

## Take your work into another editor

Story now exports text and tables as Markdown or UTF-8 JSON. In Spreadsheet, select the cells you need and download the reviewed range in either format. Keep your original for images, formulas and page layout.

## Send results to the right page

With LocalGPT 9.0.9, choose the publication and page before approving a document. PublisherStudio can render a text PDF on the server while the publication stays in the background. The editable Story goes into available space on that page. If a connection drops, a unique match can resume the handoff. If several tabs match, choose the destination again.

## Review a page or a video frame

Open a PDF in your browser or pause a video. In Picture Studio, choose Capture, then Tab or screen. Select the intended tab in the browser picker. Review the captured image with a local vision model and check the text before sending it to Edit Story.

[Changes and test coverage](maintenance/changelogs/CHANGELOG-v5.3.8.md) · [Qualification](docs/architecture/task-ledger.md)

Release notes written and contributed by Codex.

## PublisherStudio 5.3.7 · Lost Lemur

## .NET 10.0.16 and DevExpress 26.2.3

PublisherStudio now uses DevExpress 26.2.3 for Blazor, RichEdit and ASP.NET Core Spreadsheet. The editor and exported websites use the matching DevExtreme browser assets and generated public runtime license. The release uses .NET SDK 10.0.405. Version 5.3.6 was skipped.

## macOS installer correction

We withdrew 5.3.5 because the Mac installer could leave the application readable only by the system administrator. Installation could finish successfully even though the app would not open from Applications. Codex used a restrictive file creation mask during packaging and missed this in verification. This replacement uses the normal release environment and the same release scripts.

If you installed 5.3.5, quit PublisherStudio and use the 5.3.7 installer for your Mac. Open PublisherStudio from Applications. Keep your existing application data.

*The Undersuperiority Series*

## Choose where Windows setup downloads files

Setup tries GitHub first. If GitHub is unreachable or times out, setup can fetch the application and setup ZIPs from the [official website](https://localgptbymichi0403.legendarymichi.eu/publisherstudio/#downloads). The usual one-click flow adds no prompt or pause.

Use `--release-source website` for direct downloads, `--release-source github` for GitHub only or `--release-source auto` for the default. Explicit local ZIP paths retain priority. The website can serve a different release while its catalog is being updated.

[Setup guide](src/PublisherStudio.InstallerConsole/README.md#windows-release-source) · [Changelog](maintenance/changelogs/CHANGELOG-v5.3.7.md) · [Qualification](docs/architecture/task-ledger.md)

Michi0403 pioneered PublisherStudio and its integration with LocalGPT. This release text was written and contributed by Codex.

## Linux content rating review for 5.4.2

Review Streaming Studio with chat and broadcasting enabled. Platform chat can show and send unmoderated messages. Broadcasters can transmit live audio and video without a required moderator. Platform account names can identify participants and the operator can send identifiable data to a configured service. This accounts for the four intense social attributes. Local editing alone needs none of those connections.

Use the [OARS questions](https://hughsie.github.io/oars/generate.html) for the capabilities and examples that ship. Revisit the MetaInfo file in `build/flatpak` when sample content, communications, payments, data sharing or provider defaults change. Check the Flatpak and AppImage metadata with AppStream. Regional labels vary. These attributes cannot predict imported content or live model responses. For Steam, complete the [separate content survey](https://partner.steamgames.com/doc/gettingstarted/contentsurvey) including AI features and safeguards before submission.
