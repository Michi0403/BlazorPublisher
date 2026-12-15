# PublisherStudio setup · Unreleased

- **Closed in source** — choose `--release-source website` for direct Windows downloads or `--release-source github` for GitHub only. The default `auto` tries the official website when GitHub is unreachable. The existing one-click actions, local ZIP overrides and shortcuts remain available.
- **Verified** the [Windows check](https://github.com/Michi0403/BlazorPublisher/actions/runs/49424776352) with standard input closed, simulated outages and both PowerShell installer checks. Live downloads for x64, ARM64 and x86 matched the 5.3.4 archives.
- **Partial validation** — a native Windows installation and update are pending. The published 5.3.4 installer predates this option.

Release text written and contributed by Codex.
