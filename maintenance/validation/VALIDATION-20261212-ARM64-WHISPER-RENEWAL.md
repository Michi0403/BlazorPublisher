# PublisherStudio 5.3.1 on Apple silicon

The regular Release script built the Apple silicon packages from `31aa2cf8` on the external SSD. Apple notarized the DMG (submission `5d5de260-e741-452a-8e1d-7960e317a67d`) and PKG (submission `cd24a71c-56dd-4131-a260-df5e7baa7eff`). Both stapled tickets validated and Gatekeeper accepted the installer. Every entry in the release SHA-256 manifest matched, including the packaging helper and protocol NuGets. The installer SHA-256 is `0ede85d17bd3046f959ee89fa7dab6d25975cdf054266c9361e31c03c5e5540e`.

## What reopened in the ordinary editor

The test ran the strictly signature-verified application from the installer payload in a separate SSD profile. In Edge, File → Open publication loaded the existing native publication containing the earlier Whisper training result. The editor displayed “Please record the acorn inventory after the second count.” File → Save publication wrote a copy named *Whisper release verification 531*. A fresh editor tab initially showed an untitled publication. File → Open publication reopened the saved copy with the same title and sentence. The saved JSON was 22,181 bytes and its SHA-256 was `8f64c8a85c669130d0c7314cd97ee1e4168f281ddafa9037a0f49e909d4c8a9d`.

The original transcript reached that earlier publication through fixture transport. This run establishes native save and reopen in the signed 5.3.1 editor. A fresh signed transfer from the running LocalGPT candidate, approval at the connected receiver, and replay of that exact operation still need a live result. The existing installed applications stayed open throughout the release checks.

## Trust renewal

The saved-peer fixture renewed an expired binding for 30 days, reloaded the original keys and both expiries, and rejected incorrect MFA, a changed fingerprint and a revoked peer. The installed owner-paired applications previously reconnected, exchanged a ping and advertised 261 capabilities. The new signed packages ran in separate profiles. Renewal against the owner's saved trust through the 5.3.1 UI remains open.

[Earlier trained Whisper and native receiver evidence](ACORN-ZERG-PUBLISHER-WORKBOOK.md)
