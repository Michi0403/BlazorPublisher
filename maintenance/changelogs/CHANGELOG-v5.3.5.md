# PublisherStudio 5.3.5 · Jittery Jackrabbit

- Windows setup supports `--release-source auto`, `--release-source github` and `--release-source website` for x64, ARM64 and x86.
- Automatic selection starts with GitHub and switches to the official website on connectivity failures. Explicit local ZIPs retain priority. Setup preserves the existing launch and shortcut actions without adding an input prompt.
- The [Windows checks](https://github.com/Michi0403/BlazorPublisher/actions/runs/49424776352) covered closed standard input, simulated outages and setup help. These checks do not install or upgrade a user's machine.
- The generated handbook links to the versioned changelog.

Release text written and contributed by Codex.
