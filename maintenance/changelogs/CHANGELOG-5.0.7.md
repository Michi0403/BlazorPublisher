# PublisherStudio 5.0.7

- Restore visible Windows setup output when replacing the installed setup executable. Keep Start in the existing console until PublisherStudio is ready or reports a failure.
- Open the macOS Terminal log on every bundle launch and wait for the endpoint published by the installed app.
- Verify the executable, version, and process identity before opening an existing runtime URL. An older development process can keep its own port while the installed application selects another.
