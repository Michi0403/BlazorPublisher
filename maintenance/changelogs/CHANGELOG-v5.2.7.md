# PublisherStudio 5.2.7 · Steady Stoat

PublisherStudio keeps more of the original publication intact in print and offline exports, and reports which spreadsheet edits actually reached the document.

## Publication output

- Print from the publication layout with the intended page sizes and breaks. Editor controls and transient notices stay out of print flow.
- Export videos using a compatible browser format when conversion is available. The exporter checks that the first frame decodes, and retains the original with an explanation when conversion fails.
- Render the corrected ornaments on the Help PDF cover across platforms.

## Spreadsheet AI

- Verify Council workbook edits in the owning editor before reporting completion. The applied cells and formulas can be checked after saving and reopening the workbook.

## Installation and release tooling

- Restore the licensed DevExtreme browser assets from the pinned npm lockfile. Release cleanup preserves restored npm tools, and source fingerprints use the lockfile while excluding the generated dependency tree.
- Keep the installer’s compile preflight portable and resolve native runtime packs during the target publish.
- Use polling for configuration changes in the macOS launcher to avoid the filesystem-watcher startup stall observed on some Macs.
- Use the independently versioned LocalGPT release-packaging helper 1.1.3 for help generation and native packaging. Standalone builds can bootstrap the helper anonymously from pinned public source, and sibling checkouts can build it locally.
