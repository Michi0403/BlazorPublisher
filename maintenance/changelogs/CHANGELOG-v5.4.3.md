# PublisherStudio 5.4.3 · Sheepish Sandpiper

[Published 30 December 2026](https://github.com/Michi0403/BlazorPublisher/releases/tag/v543)

- Make FFmpeg installation an explicit choice and include third-party notices in the installers.

We’re sorry our earlier setup made the terms of optional tools hard to find. We reviewed the installers and added the browser library notices to the application, Setup and the Mac license screen.

- Setup leaves FFmpeg optional during installation and updates, including `--all`. Native Linux packages no longer require it.
- The Apple Silicon installer opened successfully. The x64 Flatpak started on SteamOS, and Debian, Ubuntu, Fedora and Arch container installation checks passed. Linux ARM64 packages were cross-built and inspected. Native ARM64 testing remains open.
