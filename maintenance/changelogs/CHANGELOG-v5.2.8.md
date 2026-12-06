# PublisherStudio 5.2.8 · Steady Stoat

- Merge and verify the complete offline handbook with the shared managed release-packaging helper. Release builds skip external PDF rewriting even when Ghostscript or qpdf is installed.
- Install RPM tooling through Homebrew only when requested with `-ProvisionNativePackagingTools`. Builds continue to use an installed RPM builder when available.

[Changes introduced in PublisherStudio 5.2.7](CHANGELOG-v5.2.7.md)
