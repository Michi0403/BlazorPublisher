# LocalGPT and 1-Wire

PublisherStudio works without LocalGPT. The 1-Wire connection is an optional local collaboration path.

## Discovery and connection

PublisherStudio keeps LocalGPT discovery network activity idle by default. Opening **Connect LocalGPT** in the PublisherStudio frontend explicitly activates the compact UDP discovery listener on port `51141`; leaving that frontend workflow releases the request, and an established LocalGPT transport can suspend discovery because the peer is already known. A selected peer can then establish the larger approved transport over TCP port `51140`. Deployments can change the activation policy through `OrganicPlugins` configuration, but the shipped policy is frontend-on-demand.

Discovery does not grant control. The user must approve the link, and each protected eye, hand, screen, spreadsheet, media, or publishing capability remains subject to its permission policy.

## Default ports

- PublisherStudio web host: `58071`
- LocalGPT 1-Wire TCP: `51140`
- LocalGPT discovery UDP: `51141`

These contracts stay separate so both applications can run side by side.

## Protocol ownership

The shared wire protocol is versioned independently and consumed from the authoritative `LocalGPT.WireProtocolVersion` package. PublisherStudio does not carry a second copy of the protocol project.

## Live organic capability synchronization

Once both frontends approve a link, PublisherStudio keeps its effective organic capability directory synchronized without requiring either application to restart or reconnect. The serializable deployed/user DX-function catalogs are watched for replacement or content changes, and peer permission changes use the same notification path. Changes are coalesced and PublisherStudio sends a fresh `CapabilityResponse` over the existing protected 1-Wire connection.

LocalGPT updates the already-linked peer registry immediately. PublisherStudio also answers explicit `CapabilityRequest` and `SkillRequest` messages, and performs a fresh comparison when `HelloAck` arrives so a catalog edit made while link approval was pending is not lost. This refreshes descriptors for functionality already executable by PublisherStudio; it does not attempt to load arbitrary new .NET code into the running process.

## Quiet standalone behavior

When LocalGPT is absent, PublisherStudio continues normally and does not bind the LocalGPT discovery UDP socket until the frontend connection workflow requests discovery. The Organic Plugins page reports that no peer is connected instead of treating the optional capability as an application failure.

## Runtime identity and small devices

PublisherStudio identity and secrets are generated at runtime; they are not shipped as a shared default credential. Small peers such as an ESP32 can participate only through an approved capability and transport profile. Discovery alone never grants an ESP32—or any other peer—permission to capture, publish, or control content.

## Traffic journal

Every 1-Wire packet PublisherStudio sends or receives is journaled: TCP envelopes in both directions (including frames that are rejected before they reach application code), the HTTP/JSON profile lookup made by **Connect by URL**, the HTTP/JSON add-on endpoint's requests and responses, and every UDP discovery datagram received while discovery listens (ignored ones included, with the reason).

The journal writes to the log category `PublisherStudio.Services.OrganicPlugins.OrganicWireTrafficJournal`:

| Level | What is written |
| --- | --- |
| Information | One line per packet: sequence, direction, transport, message type, message and correlation id, capability, peer, remote endpoint, frame size, security mode and outcome. Rejected or failed packets are written at Warning with the reason. |
| Debug | The decrypted payload of each packet, as selected by `PayloadMode`. |
| Trace | The raw frame exactly as it crossed the wire (encrypted when the peer is MFA-protected). |

The **Protocol settings and diagnostics** section of the LocalGPT AI Assist page shows the same packets live: filter by text, direction, transport or problems, pause the view, and select a packet to read its payload and raw frame.

Settings live in `OrganicPlugins:Traffic` and apply without a restart when the settings file changes:

| Setting | Default | Meaning |
| --- | --- | --- |
| `Enabled` | `true` | Journal packets at all. |
| `PayloadMode` | `Full` | `Full` keeps the decrypted payload, `Redacted` masks values of secret-like JSON properties, `None` keeps no payload. |
| `IncludeRawFrame` | `true` | Keep the raw wire frame (logged at Trace). |
| `IncludeDiscovery` | `true` | Journal UDP discovery datagrams. |
| `JournalCapacity` | `1000` | Packets kept for the in-app view. |
| `MaximumStoredCharacters` | `262144` | Payload/raw-frame characters kept per packet in the view; `0` keeps everything. |
| `MaximumLoggedCharacters` | `0` | Payload/raw-frame characters written per log line; `0` logs everything. |
| `RedactedPropertyNames` | secret-like names | Property-name fragments masked in `Redacted` mode. |

`Full` payloads at Debug contain everything the peers exchanged, including prompts, documents and capability arguments. Keep Debug for the traffic category on machines whose log files you control, or switch `PayloadMode` to `Redacted`. Clearing the in-app view does not touch log files.

LocalGPT 7.0.1 keeps the matching journal on its side (`OneWire:Traffic`, category `LocalGPT.Services.OneWire.OneWireTrafficJournal`), so the same exchange can be read from both ends.

## AI Chat in publications and website exports

In the PublisherStudio ribbon, **Insert → Professional components → Visual collections → AI Chat** opens the DevExtreme Chat editor. In Div Studio, use **Insert → Interactive → AI Chat** or the matching draggable tool. Choose **LocalGPT Council** or **OpenAI (server configured)** in **AI assistant**. New AI Chat components prefer the linked LocalGPT provider. With no LocalGPT link, configured OpenAI is selected by default. Ordinary **Chat** continues to open without an AI provider.

Single-file, interactive-presentation and structured website exports retain each component’s provider. To deploy a working chat, serve the export over HTTP(S) and route the export's **AI Chat endpoint path** on that website to its AI backend. The default path is the existing PublisherStudio AI Chat bridge path. The backend must have an approved LocalGPT 1-Wire link with Council execution, a server-configured OpenAI-compatible provider, or both, according to the choices used in the publication. Keep the route behind the site's access controls. The export contains the route and component settings. Provider credentials and pairing keys remain on the backend.
## Council route and receiver verification

The sender serializes the Council team and the complete ordered list of selected model routes into the `council.run` envelope. Host-qualified selections retain the provider, model and endpoint. LocalGPT's receiver execution record identifies which route actually ran.

The PublisherStudio editor owns native insertion. For generated media it compares successive chunks, computes SHA-256, decodes the received asset and records the native object and page identity with the original content measurements. The publication serializes that record with the object. For generated text or spreadsheets, check the owning editor's DOCX text or workbook cells after saving and reopening. These checks occur after capability discovery, dispatch and approval.

## Checking stock balances

In **AI Assist**, choose **Spreadsheet / verified Excel workbook**. Select the open editor and page. With LocalGPT 8.5.0 or later connected, **Check stock balances** accepts one item per line. Enter the name, opening quantity, additions and removals separated by vertical bars.

```text
Pencils | 20 | 5 | 7
Folders | 12 | 0 | 3
```

Use a unique name per row and nonnegative whole numbers. Keep the input within 254 rows and 4,096 characters. The names go in column A in the order entered. The closing quantities in B should be 18 and 9 in this example. The last row should sum them to 27.

The movements go to the Council and to the separate LocalGPT calculation. LocalGPT can correct the numeric balances and SUM once before review. It leaves other columns alone. Check all source numbers and the proposed worksheet before approval. If the names or row order disagree, inspect the request before starting a new one. Leave the field empty for ordinary workbooks.

## When the current page is full

Review the data and the destination in **AI Council approvals**. If the order leaves the page open, PublisherStudio looks for clear space on the selected page. If the frame does not fit, it checks one new page with the same size, background and shared components. The new page and frame form a single undo step. The delivery receipt identifies the actual page and object. Silent placement keeps the current selection.

An order approved for a specific page stays on that page. If that page is full, or if even a fresh page cannot fit the frame, PublisherStudio reports the problem and leaves the publication unchanged.
