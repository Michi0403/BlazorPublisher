# PublisherStudio 5.0.4

- Stages Windows application and installer publishes under the selected release output directory, including when cross-publishing from macOS.
- Checks each requested runtime artifact and the source fingerprint before reusing a release bundle.
- Uses a separate output directory for local-only macOS releases and skips Apple notarization in that mode, including when credentials are configured.
- Keeps browser diagnostics manifests stable across host locales and excludes Finder metadata from the release source fingerprint.
- Reports the native editor session, publication, page, and object for completed document creation.
