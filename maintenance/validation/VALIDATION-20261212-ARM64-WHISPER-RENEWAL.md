# PublisherStudio 5.3.1 on Apple silicon

The regular Release script built the Apple silicon packages from `31aa2cf8` on the external SSD. Apple notarized the DMG (submission `5d5de260-e741-452a-8e1d-7960e317a67d`) and PKG (submission `cd24a71c-56dd-4131-a260-df5e7baa7eff`). Both stapled tickets validated and Gatekeeper accepted the installer. Every entry in the release SHA-256 manifest matched, including the packaging helper and protocol NuGets. The installer SHA-256 is `0ede85d17bd3046f959ee89fa7dab6d25975cdf054266c9361e31c03c5e5540e`.

## What reopened in the ordinary editor

The test ran the strictly signature-verified application from the installer payload in a separate SSD profile. In Edge, File → Open publication loaded the existing native publication containing the earlier Whisper training result. The editor displayed “Please record the acorn inventory after the second count.” File → Save publication wrote a copy named *Whisper release verification 531*. A fresh editor tab initially showed an untitled publication. File → Open publication reopened the saved copy with the same title and sentence. The saved JSON was 22,181 bytes and its SHA-256 was `8f64c8a85c669130d0c7314cd97ee1e4168f281ddafa9037a0f49e909d4c8a9d`.

The original transcript reached that earlier publication through fixture transport. This run establishes native save and reopen in the signed 5.3.1 editor. A fresh signed transfer from the running LocalGPT candidate, approval at the connected receiver, and replay of that exact operation still need a live result. The existing installed applications stayed open throughout the release checks.

## Trust renewal

The saved-peer fixture renewed an expired binding for 30 days, reloaded the original keys and both expiries, and rejected incorrect MFA, a changed fingerprint and a revoked peer. The installed owner-paired applications previously reconnected, exchanged a ping and advertised 261 capabilities. The new signed packages ran in separate profiles. Renewal against the owner's saved trust through the 5.3.1 UI remains open.

[Earlier trained Whisper and native receiver evidence](ACORN-ZERG-PUBLISHER-WORKBOOK.md)

## Installed workbook and trust checks

The installed pair then completed a fresh encrypted ping/pong and exchanged 269 capabilities. The verified workbook profile sent a real Council request to the explicitly selected *ACORN seed inventory QA* editor. On the first attempt the authenticated result contained Goal `6c1e6759-a45c-4b1f-9bf9-127cdf85bd03` in state `NeedsApproval`. The installed AI Assist UI displayed Completed because the wire exchange finished. The receiver had no verified workbook.

The status fix reads the Goal ID and state from the correlated Council response. A missing, malformed or legacy summary leaves editor verification open. The regression tested both response encodings and exercised a complete native receiver create, process restart, reopen and concurrent lost-acknowledgement replay. The workbook had 14 populated cells and one SUM formula. The reopened bytes matched SHA-256 `70b7ed5dac0d28ae43f9250121b21cc145e0133e2bd954e6e5ce865785545544`. The Release test build finished with zero warnings and zero errors. This source fix postdates the signed installer.

Both the local 7B model and the RTX 12B model produced reviewable proposals with Aster 11, Poppy 10 and a SUM over the two rows. The tester intended an incoming shipment, which would give Poppy 14 and total 25. The request only said that two packs were delivered. The direction is ambiguous, so these two trials cannot support a model-error finding. Neither proposal was approved. Separate requests on the same hosts specified that the store received both packs from its supplier and none left the store. [LocalGPT model and release results](https://github.com/Michi0403/LocalGPT/blob/codex/renewal-acorn-integration/maintenance/validation/VALIDATION-20261212-ARM64-RENEWAL.md)

## Corrected workbook and release checks

The installed AI Assist workflow repeated the workbook task with explicit incoming stock. The two independent proposals from the Mac and RTX both gave Aster 11, Poppy 14 and SUM(B2:B3). The app requests approval to send each proposal to the selected *ACORN seed inventory QA* editor. The single RTX request ending in `45FD7A65` is the intended delivery. At 01:19 UTC it was still pending. Approval, creation of a single native workbook, signed readback and save/reopen of that workbook remain open. The signed Whisper transcript has a separate delivery test. [Five-host checks and corresponding workbook evidence](https://github.com/Michi0403/LocalGPT/blob/d4fdd7f6318f0fa56e7a15ba4e767ee85b691ea9/maintenance/validation/VALIDATION-20261212-ARM64-RENEWAL.md)
