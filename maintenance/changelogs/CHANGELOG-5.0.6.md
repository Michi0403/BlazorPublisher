# PublisherStudio 5.0.6

- Align the macOS release with LocalGPT. Package the requested runtimes first, then notarize each signed DMG and PKG sequentially and collect every result before publishing.
- Preserve hash-verified packages for retries, recover submission IDs using UTC timestamps, and staple tickets on a validated copy of each signed package.
- Document the signing and notarization setup for new Macs.
