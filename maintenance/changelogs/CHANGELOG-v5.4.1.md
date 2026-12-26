# PublisherStudio 5.4.1 · Shy Shrew

**In development.**

- Browse user files, generated media, exports and logs from the File menu without closing the publication.

## Storage interaction checklist

- [ ] Verify File menu access and keyboard, touch and pointer commands on the same service.
- [ ] Verify dialog containment, input focus, cancellation and cleanup.
- [x] Verify local diagnostics and user notifications without logging paths or content.
- [ ] Verify opening and closing storage preserves the publication. This utility has no canvas object, layer commands or render and export output.

The macOS folder test covers duplicate names, traversal, local connections and Windows device-name policy. Native Windows and Linux, first-open styling and live input checks are pending.
