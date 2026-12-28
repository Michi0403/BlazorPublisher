# PublisherStudio documentation

**Version 5.4.2**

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

[🐾 Download the Kawaii handbook](~/PublisherStudio-5.4.2.pdf)

## Save a text copy

In Story, use **Export → Download document → Text and tables only** to save Markdown or JSON. The copy uses the current edited body. Standard headings, direct bold and italic runs and simple tables can carry into Markdown. Lists become bullets, links keep their text, and media and page layout are omitted.

In Spreadsheet, select the cells and open **Create data object from selection**. Check the first-row setting and column names. Choose **Markdown** or **JSON** to download the whole selected range as text. Close the preview without creating a data object if you only need the file. Keep the original workbook for formulas and formatting.

## Steam Deck and Linux setup

In Desktop Mode, run setup as the same user who will launch PublisherStudio. Keep SteamOS read-only.
Setup and the application use `$XDG_DATA_HOME/PublisherStudio` or `~/.local/share/PublisherStudio`.
Check that the desktop and Steam shortcuts use the same absolute data home before starting.
Check **File → Storage** and the path report in `Configuration/path-layout.json`. Media and project folders follow your configured paths.

### Video Studio preview

The video overlay shows source time. **Playhead** under the sequence follows the marker in project time, including the clip's trim, position and playback speed. Use the timeline to commit an edit. Playing the preview alone leaves the publication unchanged.

### Controller shortcuts

The editor opens its separate, read-only Story converter only when an approved 1-Wire export needs it. Closing the editor cancels a conversion in progress.

Press and release a gamepad button. The first press connects the device. Wait for the controls to return to neutral. The strip shows the active commands and reflects button swaps. With a standard Xbox layout, A chooses, B backs out of the action menu, Y or View switches between direct and cursor control, and Menu opens the target’s context menu when available. For other layouts follow the badges. Raw controllers show browser button indices.

- Use the D-pad to move the highlight between controls. In direct mode the left stick also navigates when the editor or game does not need it. Hold a direction to repeat. A selection fires once per press. Typing, pointer input and touch take priority. Use **Steam + X** for the on-screen keyboard.
- Press the **right stick (R3)** or choose **Controls → Actions → Ribbon**. Left and right switch tabs or step through commands. Up and down move between tabs, available commands, quick insert and the page. Return up the same column to the selected tab. Press **A** to run a command. For keyboard access, press ↑ in the Controls panel or choose **Ribbon**, then use arrows and Enter. Escape or Tab leaves arrow navigation.
- On the page, choose **Next object** to select a frame and give the canvas focus. With an unlocked selection, use the left stick to move it, X to duplicate, LB/RB to move one layer and LT/RT to send it to the back or front. A selects the next object. B clears the selection. **Controls → Actions** opens the same menu by touch.
- In cursor mode, use the D-pad to jump between controls, the left stick to point, the right stick to scroll, A to select and LB for the target’s context menu. Tap Menu for context. If the target has no menu, **Actions** opens.
- Press the left stick (L3) or **F9** for **Actions**. Under **Change shortcut**, select a stick to cycle its destination. The badges update immediately. This browser saves the choice. Press F9 or Escape to close Actions. Shift+F6 and Shift+F7 run the same shortcuts. R3 starts on the ribbon. RT selects in cursor mode. When a frame owns direct input, LT and RT change its layer. Use **F8** to switch modes. Steam Input can map the D-pad to arrows. Editors keep their normal arrow keys.
- A small paw marks a press. Gamepad input shows the physical button label. When Steam maps the trigger to a left click, the browser receives a pointer press and shows the paw alone. Reduced motion keeps the paw still. Typing fields stay clear.
- Hold Menu and point up to switch modes, left or right to step through focus, or down to swap two buttons. Release Menu while pointing. Center the stick to cancel before release.
- To swap, release the buttons and press two individually. Menu cancels. To reset, choose Swap, press View, release it, then press Menu. Menu and the system button stay reserved. Mappings stay in this browser for this controller model and site.
- For a keyboard layout, use **Shift+F8** outside text fields, then arrows and Enter for focus or scrolling. Escape closes the wheel. Touch can choose an action directly. When switching controllers, release the previous device first.

In an exported presentation with playback controls visible, use a standard gamepad in the focused browser window. Press D-pad right to run the next animation or advance. D-pad left returns to the previous page. The shoulder buttons go directly to the previous or next page. Release before stepping again. The player leaves fields, video controls and embedded panels in charge of their own input. For other layouts, map the arrow keys in Steam Input. The exported player does not read the editor’s saved button swaps.

If Steam sends only pointer events, choose **Gamepad with Mouse Trackpad** for the Edge Steam shortcut. For Edge Flatpak on Steam Deck, [Microsoft’s setup guide](https://support.microsoft.com/en-gb/edge/xbox-cloud-gaming-in-microsoft-edge-with-steam-deck) includes read-only access to `/run/udev`. Fully exit Edge and its installed web apps after changing permissions.

#### Input design

Keep the actions, their labels and current availability together. Resolve physical buttons at the input boundary. A future pointing device can focus the same targets, select, cancel and open the same menu. Opening an overlay gives it exclusive input until dismissal and release. A focus change alone must never run an action. Keep existing confirmation steps in the owning screen. The browser implementation does not include a VR or AR runtime.

### Input and media on SteamOS

Open **Controls** next to the canvas Mouse indicator. Press and release a gamepad button and check the reported input. Use **Switch mode** or F8 while this panel is open. If only pointer or keyboard events arrive, use a Steam Input gamepad layout or assign Tab, Shift+Tab, Enter and Escape. An editor keeps its keyboard focus.

Keep SteamOS read-only. Check **File → Storage** for the data root. A verified executable placed at `Tools/ffmpeg` there can be detected without changing PATH. Explicit media configuration and bundled paths take precedence. Check **Media Converter Studio** for the actual version and encoders.
