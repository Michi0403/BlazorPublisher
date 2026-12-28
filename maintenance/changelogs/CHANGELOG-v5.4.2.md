# PublisherStudio 5.4.2 · Modest Marmoset

**In development.**

- **Partial** — Prepare per-user installation on SteamOS and verify shared folder locations. Native acceptance is pending.

## Interaction checklist

- [ ] Verify quarterly labels stay text and Revenue is the first numeric measure in the editor and exported website. Check locales, explicit mappings and existing files.
- [ ] Check selection, move, resize, rotation, duplicate, delete, four layer orders and story undo/redo through the shared canvas and Studio.
- [ ] Verify keyboard, pen, touch and gamepad routing, menu and overlay stacking, focus return and cancellation cleanup.
- [ ] Compare HTML, website, SVG, raster, PDF and video output. Check error notifications, diagnostics and resource cleanup.

- [ ] Verify first launch and repeat launch from the desktop and Steam.
- [ ] Open File → Storage by keyboard, touch and pointer. Check focus return, overlay containment and preservation of the active publication.
- [ ] Verify diagnostic feedback on inaccessible folders and recovery after restart.

No new canvas objects, layer commands or render and export behavior are planned.

- Shared the Linux user folder resolver between setup and the application. New profile directories are private.
- Added a Menu wheel for focus, mode changes and per-controller button swaps. Run `node tests/controller-wheel.cjs` for the event checks. Physical input tests remain open.

- Reuse the ordered DocFX page list between print batches and check repeated Linux link targets once per validation pass.
- Added a canvas input check, keyboard mode switch and Linux profile FFmpeg discovery. SteamOS setup avoids system package changes.
- Add an optional native Flatpak bundle and verify requested Linux package names on resume. Package installation and updates remain untested.
- Keep alphanumeric labels such as Q1 out of the numeric chart measures when importing quarterly data.
- Match PublisherStudio Setup to the web version and check the existing 1-Wire traffic and version contract during local development builds.
- Synchronize the Video Studio playhead label and marker during preview. Account for the selected segment speed and roll over the displayed time at minute and hour boundaries.
