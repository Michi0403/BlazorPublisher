# PublisherStudio 5.4.2 · Modest Marmoset

**In development.**

- **Partial** — Prepare per-user installation on SteamOS and verify shared folder locations. Native acceptance is pending.

## Interaction checklist

- [ ] Verify first launch and repeat launch from the desktop and Steam.
- [ ] Open File → Storage by keyboard, touch and pointer. Check focus return, overlay containment and preservation of the active publication.
- [ ] Verify diagnostic feedback on inaccessible folders and recovery after restart.

No new canvas objects, layer commands or render and export behavior are planned.

- Shared the Linux user folder resolver between setup and the application. New profile directories are private.
- Added a Menu wheel for focus, mode changes and per-controller button swaps. Run `node tests/controller-wheel.cjs` for the event checks. Physical input tests remain open.

- Reuse the ordered DocFX page list between print batches and check repeated Linux link targets once per validation pass.
- Added a canvas input check, keyboard mode switch and Linux profile FFmpeg discovery. SteamOS setup avoids system package changes.
