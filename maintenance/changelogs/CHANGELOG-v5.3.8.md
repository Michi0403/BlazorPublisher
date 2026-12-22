# PublisherStudio 5.3.8 · Mumbling Mole

**In development.**

## Editor export checklist

- [ ] Use existing ribbon command paths and verify keyboard, mouse, pen, touch and controller access.
- [ ] Preserve selection, unsaved edits and native project save. Check modal and notification behavior on failure or cancellation.
- [ ] Check UTF-8 output, escaped Markdown, explicit formatting loss and download cleanup.
- [ ] Verify native and website export contracts and license assets. No canvas objects, layer ordering or media renderer changes are planned.

## Portable copies

In Story, open **Export → Download document → Text and tables only**. In the Spreadsheet editor, choose **Create data object from selection** and download the reviewed range without creating a data object. Both offer Markdown and UTF-8 JSON. Keep the original file for layout, images, annotations, formulas and formatting.

## LocalGPT delivery

Document approval checks for a main publication before consuming an order. Open the intended page and approve there. A reconnected tab can receive a page-bound Story when the publication and page match uniquely. The server renders approved plain text to PDF before inserting an editable Story. PublisherStudio checks the selected page for free space and leaves existing elements alone.

The 1-Wire catalog describes browser and server work per method. Inspect open publications with `publisher.sessions.list` and pin a document to the intended publication and page. A protected status request can retrieve a stored file after reconnection without creating another object.

## Tab capture and editable text

Picture Studio and approved 1-Wire requests share the same screen picker. Add a page or paused video as a layer, choose an installed vision model and compare the text with the visible canvas. Place the reviewed draft in a new Story and open it after closing Picture Studio. Incoming formatted Word requests reuse the existing Markdown importer. Plain text and verified transcripts stay literal.
