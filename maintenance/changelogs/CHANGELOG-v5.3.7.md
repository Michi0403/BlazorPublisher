# PublisherStudio 5.3.7 · Lost Lemur

## .NET 10.0.16 and DevExpress 26.2.3

PublisherStudio now uses DevExpress 26.2.3 for Blazor, RichEdit and ASP.NET Core Spreadsheet. The editor and exported websites use the matching DevExtreme browser assets and generated public runtime license. The release uses .NET SDK 10.0.405. Version 5.3.6 was skipped.

## macOS installer correction

We withdrew 5.3.5 because the Mac installer could leave the application readable only by the system administrator. Installation could finish successfully even though the app would not open from Applications. Codex used a restrictive file creation mask during packaging and missed this in verification. This replacement uses the normal release environment and the same release scripts.

If you installed 5.3.5, quit PublisherStudio and use the 5.3.7 installer for your Mac. Open PublisherStudio from Applications. Keep your existing application data.

**Partial** — Installation and export checks in the installed app remain open.

Release text written and contributed by Codex.
