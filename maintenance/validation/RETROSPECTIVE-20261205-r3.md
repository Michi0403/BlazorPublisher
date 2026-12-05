# PublisherStudio QA retrospective

December 5, 2026 · QA branch `codex/qa/20261205-r3/rtx3060`

The [installed acceptance matrix](VALIDATION-20261205-r3-rtx3060.md) records 3 passes, 6 failures, 4 blocked checks, and 12 pending checks, including shared cases. Those are the installed run's dispositions. The replacement PDF verifies the QA print fix in the browser PDF path. Installed retest and Windows system-driver portrait output remain open. The priorities below are follow-up proposals.

## What worked

- **Authoring survived a real save and reopen.** The RichEdit RTF fixture retained its headline, Unicode, two bullet lines, table, and link through reopening and HTML export. File → New followed by Cancel preserved the saved story. That sequence gave me confidence in the ordinary editing workflow.
- **The specialist editors produced artifacts I could inspect.** Picture Studio's Undo and Redo and saved layers were easy to verify against the merged PNG and layered SVG. Video trim committed from the keyboard, and playback provided an observable result. A title animation kept its trigger and duration after reopen. These individual outcomes made the test more informative than a ribbon inventory.
- **The compact preview remained usable.** The phone preset exposed the chat composer. The offline HTML export loaded its image and advanced at 390 CSS pixels with zero external requests. I would keep both checks as small release regressions.

## What frustrated me

- **Print made a publication look like an editor screenshot.** The installed output picked up an unrelated notification and rotated the visible publication content in a portrait sheet. The patched browser PDF was upright and clean. The Windows system dialog could still produce sideways output when Portrait was selected. A user should be able to tell from preview which page geometry the selected destination will use.
- **Document identity and save state were hard to trust.** The reopened publication's title survived into its presentation export, but the name control initially showed Untitled Publication. The formatted clipboard attempt did not apply. Both are frustrating because they make a functioning document look unsaved or leave the author unsure which formatting survived.
- **AI completion was too far removed from the document.** The workbook reported Finished while the saved sheet still lacked D1 and D2. The phone Chat's verified answer was in the Council transcript, while delivery into its source panel went unobserved before the panel was recreated. French translation selected a different Council team from the one visible in the editor and timed out. The German response kept the number and placeholder and still fell short on wording, escaping, and format. The interface made it easier to find messages about the work than to verify the result in place.

## Fixes I would tackle first

| Priority | Change | Evidence of a fix |
| --- | --- | --- |
| 1 · P09 print | Make page thumbnails, destination, paper size, and orientation visible before saving. Keep the publication-sized browser PDF path clear. If the Windows driver imposes different geometry, surface the effective setting before the author commits. | Use the real ribbon on the installed build. Verify the browser and Windows system paths separately with four populated landscape pages and a mixed-size or mixed-orientation publication. Inspect each sheet for the expected text and media, upright orientation, clipping, and editor chrome. Include a deliberately blank page as its own case. |
| 2 · P03, P07, W02–W03 delivery | Keep the request attached to the originating document, panel, and revision through reconnects. Show approval, generation, proposal, application, and saved state in that editor. Offer recovery when the target has changed. | Reconnect or recreate the panel between request and response. The expected reply or cell values appear once in the same editor. Save, download, and reopen to verify the values and formulas. A stale target shows an actionable status and retains its saved content. |
| 3 · P02, W01 translation | Carry the selected Council team through dispatch. Let the author compare the original and proposed text before applying it, with a clear undo path. Check placeholders, counts, line breaks, escaping, and format before offering the change. | Apply and undo the small French and German fixtures in the owning story. Reopen or export independently. Review natural wording as well as exact tokens and intact links or formatting. |
| 4 · P01–P02 editing feedback | Bind title display and exports to the same saved publication identity. Give clipboard failures specific feedback and keep keyboard commit and cancel behavior visible around form inputs. | Rename and independently reopen a publication. Verify the name control, export title, and page geometry agree. Exercise formatted paste and cancel with Unicode, links, lists, and tables. |
| 5 · P04–P08 fidelity | Spend the next coverage pass on the transitions that can lose work. Start with image crop and layer reopen, trimmed video with captions, and a long phone Chat reply. | Verify exported and reopened geometry, playable media and captions, and preserved scroll and keyboard focus at phone width. Use a media-rich publication for this pass. |

## How I would improve the test

I supplied an early four-page PDF from a fixture with content only on page 1. I should have checked the saved source's visible object count on every page before calling that a multi-page content test. The follow-up starts with a [native fixture with four populated pages](fixtures/four-populated-print-pages.pubstudio.json) and pairs the [PDF](evidence/20261205-r3/four-populated-print-pages.pdf) with [per-page evidence](evidence/20261205-r3/four-populated-print-pages.json). It is a useful text-and-geometry proof. A designed mixed-media publication would exercise image placement, font substitution, margins and clipping in ways this simple fixture cannot.

I would keep four assertions for each round trip. Open the saved fixture, perform the ribbon action, inspect the actual destination output, and reopen the saved artifact in a fresh session. Record edition and build, browser or driver destination, page dimensions, expected content per page, and the original case ID. For workbook and story edits, compare the targeted cells or text before and after the operation. For visual PDF checks, inspect every page and pair the render with page-box and text assertions.

Revisit the installed print patch and owner-editor delivery first. The installed repair, Quit and cold boot cases still require an operating window. Restart during an active request requires a disposable setup. The remaining media and editing subcases are itemized in the acceptance matrix. [Companion LocalGPT retrospective](../../../LocalGPT/maintenance/validation/RETROSPECTIVE-20261205-r3.md)
