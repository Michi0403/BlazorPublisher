# PublisherStudio 5.2.8 · Steady Stoat

Changes since the public [PublisherStudio 5.2.2 release](https://github.com/Michi0403/BlazorPublisher/releases/tag/v522).

## Publishing and export

- Print from the publication layout with the intended page sizes and page breaks. Editor controls and transient notices stay out of print flow.
- Export video in a browser-compatible format when conversion is available. The exporter checks that the first frame decodes and retains the original with an explanation if conversion fails.
- Render the corrected ornaments on the Help PDF cover across platforms.

## Spreadsheet AI

- Verify Council workbook edits in the owning spreadsheet editor before reporting completion. Applied cells and formulas can be checked after saving and reopening the workbook.

## Installation and release builds

- Restore the licensed DevExtreme browser assets from the pinned npm lockfile. Release cleanup preserves restored npm tools, and source fingerprints use the lockfile while excluding the generated dependency tree.
- Keep the installer compile preflight portable and resolve native runtime packs during the target publish.
- Use polling for configuration changes in the macOS launcher to avoid startup stalls observed on some Macs.
- Merge and verify the complete offline handbook with the shared managed release-packaging helper. Release builds skip external PDF rewriting even when Ghostscript or qpdf is installed. Standalone builds can bootstrap the helper anonymously from pinned public source, and sibling checkouts can build it locally.
- Include the shared release-packaging helper and 1-Wire NuGet packages alongside the installer and platform downloads.
- Use an installed RPM builder when available. Homebrew RPM tooling is installed only with `-ProvisionNativePackagingTools`.

[Full source comparison from v522](https://github.com/Michi0403/BlazorPublisher/compare/v522...663125a92e9e1857eea7e3d73e26b3bee4832b4b)
