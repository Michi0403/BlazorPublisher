# PublisherStudio 5.3.5 · Jittery Jackrabbit

*The Undersuperiority Series*

## Choose where Windows setup downloads files

Setup tries GitHub first. If GitHub is unreachable or times out, setup can fetch the application and setup ZIPs from the [official website](https://localgptbymichi0403.legendarymichi.eu/publisherstudio/#downloads). The usual one-click flow adds no prompt or pause.

Use `--release-source website` for direct downloads, `--release-source github` for GitHub only or `--release-source auto` for the default. Explicit local ZIP paths retain priority. The website can serve a different release while its catalog is being updated.

[Setup guide](src/PublisherStudio.InstallerConsole/README.md#windows-release-source) · [Changelog](maintenance/changelogs/CHANGELOG-v5.3.5.md) · [Qualification](docs/architecture/task-ledger.md)

Michi0403 pioneered PublisherStudio and its integration with LocalGPT. This release text was written and contributed by Codex.
