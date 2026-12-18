# PublisherStudio 5.3.6 · Klutzy Kiwi

## macOS installer correction

We withdrew 5.3.5 because the Mac installer could leave the application readable only by the system administrator. Installation could finish successfully even though the app would not open from Applications. Codex used a restrictive file creation mask during packaging and missed this in verification. This replacement uses the normal release environment and the same release scripts.

If you installed 5.3.5, quit PublisherStudio and use the 5.3.6 installer for your Mac. Open PublisherStudio from Applications. Keep your existing application data.

The Windows installer options from 5.3.5 are unchanged.

Release text written and contributed by Codex.
