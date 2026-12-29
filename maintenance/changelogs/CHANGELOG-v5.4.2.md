# PublisherStudio 5.4.2 · Modest Marmoset

**In development.**

- Allow a native Linux builder to handle Linux packages with the opt-in Mac and Windows switch `-SkipLinux`. The default targets remain unchanged.
- Keep generated help paths relative to the checkout and omit external cache locations from Pages and bundled documentation.

- Verify the LocalGPT 1-Wire NuGet and DLL across all release targets, refresh stale restores, and check the package again on resume.
- Build Linux x64 and ARM64 packages together on x64, including optional Flatpaks and native Arch pacman packages. Check Debian, Ubuntu, Fedora and Arch installs with rootless Podman on matching hardware.
- Repack DEBs with native dpkg-deb to avoid unsupported PAX headers while retaining LocalGPT.ReleasePackaging 1.1.3.
- Declare runtime dependencies for clean installs. Preserve .NET binaries during RPM packaging and keep legacy tracing optional.
- Require the Linux application and console installer ZIPs alongside the native packages, with matching source and version stamps and executable launchers.
- Check the generated DevExtreme public registration at canvas and popup initialization. Restore it through the vendor configuration API if another integration changes it. Diagnostics omit all key values.
- Included reviewed OARS 1.1 content attributes in Linux AppStream metadata for Flatpak and AppImage.
- Use content-specific URLs for the DevExtreme runtime and its generated browser license so a replacement key refreshes independently of the package version.
- Fixed Flatpak validation of hidden Linux staging folders. Include application metadata and consistent access permissions in AppImages.
- Keep other build configurations available during release cleanup and support AppImage builders without a FUSE device. Preserve executable permissions for the Debian dependency check and use RPM v4 for older readers. Document the strict Linux package set and Mac release handoff.
- Load the offscreen RichEdit only while an approved 1-Wire Story conversion needs it. The main editor keeps its own focus and shortcuts during normal use.
- Added Y mode switching, Menu context actions, Linux D-pad axes, keyboard navigation and configurable stick shortcuts. The right stick shortcut opens the ribbon by default.
- Updated stick labels immediately after changes and synchronized the open wheel or actions with DevExtreme dismissal. Linux, macOS and Windows builds detect a newer DevExpress license file. The spreadsheet editor refreshes its runtime, browser license and spreadsheet scripts independently when their contents change.

- **Partial** — Prepare per-user installation on SteamOS and verify shared folder locations. Native acceptance is pending.

## Interaction checklist

- [x] [Steam Deck browser checks](../validation/VALIDATION-20261228-STEAMOS.md) for a new Quarterly Sales chart, an ASP.NET Core worksheet with a formula totaling eight, and the exported presentation's embedded chart and table.
- [x] Check converted MP4 playback and verify that the video playhead label and marker agree during playback and pause.
- [ ] Check the exported presentation controls with a physical controller and touch. Run `node tests/presentation-controls.cjs` for standard button events and keyboard ownership.
- [ ] Reopen the editable file in Edge, run the downloaded HTML and verify the original heading element survives a DOCX round trip.

- [ ] Verify quarterly labels stay text and Revenue is the first numeric measure in the editor and exported website. Check locales, explicit mappings and existing files.
- [ ] Check selection, move, resize, rotation, duplicate, delete, four layer orders and story undo/redo through the shared canvas and Studio.
- [ ] Verify keyboard, pen, touch and gamepad routing, menu and overlay stacking, focus return and cancellation cleanup.
- [ ] Compare HTML, website, SVG, raster, PDF and video output. Check error notifications, diagnostics and resource cleanup.

- [ ] Verify first launch and repeat launch from the desktop and Steam.
- [ ] Open File → Storage by keyboard, touch and pointer. Check focus return, overlay containment and preservation of the active publication.
- [ ] Verify diagnostic feedback on inaccessible folders and recovery after restart.

The fixes affect automatic chart field selection and video preview time. Existing publication field selections require separate review.

- Shared the Linux user folder resolver between setup and the application. New profile directories are private.
- Exported presentations use 44 px controls, announce page changes and support standard D-pad and shoulder buttons. Enter and Space activate the focused player button.
- Added a Ribbon action, D-pad row navigation and an inset focus ring. The left stick moves the selection or free cursor. A brief paw shows pointer presses and mapped controller buttons, with a still version for reduced motion.
- Added contextual controller actions, directional focus, mapped button prompts, a touch and keyboard wheel and six localized label sets. Run `node tests/controller-actions.cjs` for the simulated input checks.
- Raised contrast in Controls and made the editor and shell use the same controller module. Select page objects by cursor or cycle through them with the primary button.
- Added a Menu wheel for focus, mode changes and per-controller button swaps. Run `node tests/controller-wheel.cjs` for the event checks. Physical input tests remain open.

- Reuse the ordered DocFX page list between print batches and check repeated Linux link targets once per validation pass.
- Added a canvas input check, keyboard mode switch and Linux profile FFmpeg discovery. SteamOS setup avoids system package changes.
- Add an optional native Flatpak bundle and verify requested Linux package names on resume. Package installation and updates remain untested.
- Keep alphanumeric labels such as Q1 out of the numeric chart measures when importing quarterly data.
- Match PublisherStudio Setup to the web version and check the existing 1-Wire traffic and version contract during local development builds.
- Synchronize the Video Studio playhead label and marker during preview. Account for the selected segment speed and roll over the displayed time at minute and hour boundaries.
