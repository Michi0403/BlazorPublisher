# PublisherStudio 5.3.8 · Mumbling Mole

**In development.** [Editor export changes](maintenance/changelogs/CHANGELOG-v5.3.8.md)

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
