# PublisherStudio setup

`PublisherStudio.Setup.exe` is the self-contained setup entry point. Its deployment contract intentionally matches LocalGPT, with PublisherStudio names and without Ollama or learning-base actions.

## Windows release source

For builds that list `--release-source` in `--help`, use one of these commands to choose where setup gets the application and setup ZIPs.

```powershell
.\PublisherStudio.Setup.exe --install-publisherstudio --release-source auto
.\PublisherStudio.Setup.exe --install-publisherstudio --release-source website
.\PublisherStudio.Setup.exe --install-publisherstudio --release-source github
```

- **auto** is the default. Try the normal GitHub release and API paths first. If GitHub is unreachable or times out, obtain both remote ZIPs from the [official PublisherStudio website](https://localgptbymichi0403.legendarymichi.eu/publisherstudio/#downloads).
- **website** goes straight to the verified Windows mirror. **github** keeps downloads on GitHub. FFmpeg keeps its own download settings.
- A source flag alone runs the normal one-click actions with that source. It adds no keypress or source prompt. Explicit local ZIP paths retain priority. To install without network access, supply both matching ZIPs and skip any optional network-dependent steps.

The mirror serves x64, x86 and ARM64 pairs. If only one half is ready, setup stops before changing the installed application. A cancelled download, a bad archive or a local disk error does not select another source. Setup checks the website byte counts and SHA-256 values, compares the embedded release and source markers, and rejects a release older than the installed version.

Run `dotnet run --project tests/InstallerReleaseSource -c Release` from the repository root for the offline tests. Append `-- --release-folder <directory>` to verify all three Windows pairs in a local release bundle with its `SHA256SUMS.txt`. Neither check runs the downloaded programs.

## One-click behavior

Double-clicking setup with no command-line arguments:

1. downloads the release matching the current operating system and architecture;
2. extracts the application ZIP into `%LOCALAPPDATA%\PublisherStudio`;
3. extracts the setup ZIP into the same root;
4. checks FFmpeg;
5. creates the required Desktop and Start Menu entries;
6. starts PublisherStudio on preferred port `58071`, with runtime fallback to an OS-assigned loopback port when that port cannot be bound.

The installation keeps the runtime wrappers from the release ZIP. A Windows x64 installation therefore contains:

```text
%LOCALAPPDATA%\PublisherStudio\
  winx64\
    PublisherStudio.Web.exe
  setupwinx64\
    PublisherStudio.Setup.exe
    Install.cmd
    Update.cmd
    Start.cmd
```

## Maintained actions

```powershell
.\PublisherStudio.Setup.exe --install-publisherstudio --start-publisherstudio --shortcuts
.\PublisherStudio.Setup.exe --update-publisherstudio --start-publisherstudio --shortcuts
.\PublisherStudio.Setup.exe --start-publisherstudio
```

The three command files above are the maintained launchers. Shortcut provisioning creates **Install**, **Update**, **Start**, and **Folder** entries on both Desktop and Start Menu. Older `--*-blazorpublisher` switches remain accepted only so an existing shortcut can reach the repaired setup.

## Update safety

Install and update extract over the existing PublisherStudio root and do not delete it unless `--force-delete` is explicitly supplied. When setup runs from its installed wrapper, it starts a temporary copy first so the setup executable and command files can be refreshed without changing the shortcut path.

Release assets keep the LocalGPT wrapper shape, for example `winx64.zip` and `setupwinx64.zip`. Setup uses those exact names for Windows x64 from either source. It never substitutes another runtime.
