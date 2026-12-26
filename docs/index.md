# PublisherStudio documentation

**Version 5.4.0**

PublisherStudio is a local-first publishing workspace for page layout, stories, spreadsheets, pictures, audio, video, streaming, interactive content, and self-contained exports.

Within the **Future2** direction it is the standalone creative/productivity side of user-owned local infrastructure: it works without LocalGPT, but can optionally cooperate with LocalGPT and approved 1-Wire peers instead of requiring a central cloud platform.

This site is the maintained product and architecture documentation. It uses the same documentation shell as LocalGPT, so navigation, search, themes, side rails, and generated API pages behave consistently. 🐾

[PublisherStudio website](https://localgptbymichi0403.legendarymichi.eu/publisherstudio) · [Feature gallery](https://localgptbymichi0403.legendarymichi.eu/publisherstudio/features) · [Downloads](https://localgptbymichi0403.legendarymichi.eu/publisherstudio#downloads)

## Choose a path

### 🌸 Use PublisherStudio

Create a publication, learn the workspace, and understand pages, objects, stories, ribbons, and export workflows.

[Open the user guide](articles/getting-started.md)

### 🎨 Build rich content

Work with stories, spreadsheets, pictures, audio, video, animation, interaction, streaming, and recording.

[Explore pictures and media](articles/pictures-and-media.md)

### 🛠️ Build and maintain it

Read the modular architecture, development requirements, installer behavior, documentation pipeline, and release checks.

[Open engineering guidance](articles/developer-build.md)

### 📚 Look up details

Browse publishing and export behavior, privacy boundaries, the optional LocalGPT connection, and the generated API reference.

[Browse reference material](articles/documentation-system.md)

## Architecture at a glance

```mermaid
flowchart LR
    U[Human author] --> UI[Blazor + DevExpress workspace]
    UI --> APP[Application services]
    APP --> DOC[Publication model]
    APP --> MEDIA["`Media generation, recording and real-time streaming services`"]
    APP --> EXPORT["Print, PDF, web<br/>and recording exports"]
    APP --> WIRE["Optional LocalGPT<br/>1-Wire boundary"]
    DOC --> STORE[(Local project data)]
    MEDIA --> DEVICE[Approved local devices]
    WIRE --> PEER[Approved LocalGPT peer]
```

The editable publication remains authoritative. Browser runtimes accelerate interaction and rendering, while C# services own project state, validation, persistence, export, and approved external connections.

## Complete documentation set

The conceptual pages are built together with compiler-generated XML documentation for public types and members. The same themed HTML site is shipped inside PublisherStudio and published to GitHub Pages.

The packaged PDF is built from the same reviewed Kawaii HTML tree as the website. It contains every maintained PublisherStudio chapter and every generated API namespace/type page; a tiny source-only or fallback PDF is rejected by the release and Pages gates.

[🐾 Download the Kawaii handbook](~/PublisherStudio-5.4.0.pdf)

## Save a text copy

In Story, use **Export → Download document → Text and tables only** to save Markdown or JSON. The copy uses the current edited body. Standard headings, direct bold and italic runs and simple tables can carry into Markdown. Lists become bullets, links keep their text, and media and page layout are omitted.

In Spreadsheet, select the cells and open **Create data object from selection**. Check the first-row setting and column names. Choose **Markdown** or **JSON** to download the whole selected range as text. Close the preview without creating a data object if you only need the file. Keep the original workbook for formulas and formatting.
