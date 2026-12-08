# PublisherStudio 5.2.9 Careful Chipmunk receiver qualification

Codex tested the Windows checkout based on `7d081618f32054b1ee7cb7024a5100f9574b442d` on 2026-12-06. The [machine-readable receipt](CAREFUL-CHIPMUNK-PUBLISHER-RECEIPT.json) records the source run's UTC time, file hashes, lengths, native object IDs and publication/page destination.

| Requirement and stage | Observation |
| --- | --- |
| CR03 route selection | The normal sender's envelope serializer received 172 LocalGPT provider/model/endpoint keys sharing one model name. All 172 emerged in the same order with the selected team. An overlength route failed before dispatch. Actual remote model execution remains unverified. |
| CR08 installed discovery and approval | PublisherStudio 5.2.2 opened its local editor and showed the saved peer. **Reconnect** reported expired 1-Wire trust. The trust panel showed reciprocal public-ticket exchange and MFA confirmation. No test request, approval or remote work followed. |
| CR08 document receiver | The production document capability handler used the actual session registry and native insertion service with a synthetic request. Replay returned the original IDs. After saving to disk and loading in a fresh editor scope, the embedded DOCX contained the requested text and the XLSX contained `Acorn` in A2 and `42` in B2. |
| CR08 media generation and transfer | FFmpeg generated a 64 × 48 PNG, a 1-second WAV and a 64 × 48, 1-second MP4. A scripted peer returned each in multiple chunks through the real download and verification service. A wrong advertised digest was rejected for each format. |
| CR08 native insertion, persistence and reopen | The editor inserted all three native objects. After a disk round trip, each replay returned the original object ID with the original content and digest. FFprobe independently read dimensions and duration from the reopened bytes. Replays with a conflicting digest or destination failed. |
| CR09-E FFmpeg preparation | A controlled executable tested missing FFmpeg, successful inventory, changed executable stamp, nonzero exit, malformed output, a hung child process with a 2-second budget, caller cancellation and a successful retry. The installed real FFmpeg and FFprobe handled generation and independent media inspection. |

The test ran the application services in-process with isolated receiver storage. The UI's browser decoder was compiled. The reopened media was separately decoded with FFprobe. A signed live transfer between the two installed apps, a process restart, a human approval and NUTS promotion or downstream learning require separate evidence.

## Reproduce the source checks

Use the repository root, .NET 10, Node.js, and colocated FFmpeg and FFprobe executables. The second fixture argument is optional and creates a new JSON file.

```powershell
dotnet build src/PublisherStudio.sln -p:BuildPublisherStudioDocumentation=false -p:SeedPublisherStudioGitHubPagesSnapshotOnBuild=false
node --test tests/js/*.test.cjs tests/js/*.test.mjs
dotnet run --project tests/NativeDelivery -p:BuildPublisherStudioDocumentation=false -- (Get-Command ffmpeg).Source
```

The application and installer build completed with zero warnings and zero errors. All 53 JavaScript cases passed. The native fixture reported 26 passing stages. Product publication and permission stores were left untouched by the fixture.

Build the release bundle from the committed revision using the [maintained release instructions](../../docs/articles/developer-build.md).
