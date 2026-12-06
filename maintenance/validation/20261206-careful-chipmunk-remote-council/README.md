# Careful Chipmunk signed Council and receiver qualification

On 6 December 2026 the packaged PublisherStudio 5.2.9 x64 application and a source-built LocalGPT paired on loopback with two disposable identities. Codex used the ordinary reciprocal pairing and one-use Human Collaboration approvals. The release ZIP came from PublisherStudio commit `9285c6c2`. LocalGPT ran a Debug build containing `312e4328` for the unavailable-route check and a Release build containing `05de8d81` for the serial Council and native receiver checks. The public fingerprints, binary hashes and 20 scoped approval IDs are in the [qualification receipt](qualification.json).

## Remote Council and Chat rejoin

| Signed request | Selected / requested | Successful / started turns | Peak simultaneous turns | Durable Council checkpoint | Durable outer goal |
| --- | ---: | ---: | ---: | --- | --- |
| [18 catalog routes and two refused loopback endpoints](mixed-council.json) | 0 / 20 | 0 / 0 | 0 | Failed | Failed |
| [18 catalog routes with the initial budgets](healthy-council.json) | 18 / 18 | 14 / 18 | 1 | Completed | NeedsApproval |
| [18 explicitly selected routes with larger budgets](bounded-council.json) | 18 / 18 | 18 / 18 | 1 | Completed | NeedsVerification |

The two refused endpoints used model tags that also existed on the healthy host. The remote native Council rejected the entire mixed request before its first provider turn. The durable subgoal receipt recorded failure, and the returned goal named `CouncilParticipantSelectionFailed` as its missing requirement. Both applications completed signed delivery and held identical decrypted results. The rejected inner result omitted the wire correlation ID. The signed request, returned work and outer goal retained the association with the native run.

Both groups of 18 used an approved one-step team, an explicitly ordered roster, one parallel model and a requested load of 15%. In the first group, two providers exhausted the context budget and two supplied no substantive answer. For the second request the operator increased the context and output budgets and explicitly selected `gemma3:4b` and `qwen3:4b` in place of `codegemma:2b` and `qwen3-vl:2b`. All 18 produced an answer in the requested order. The subgoal completed. The separate Keyaccount reviewer did not complete its review, so the outer goal still required verification.

Fresh browser contexts reopened each persisted run through Chat. Each showed the original question and two message blocks. Both serial runs listed all 18 participants and retained no memory conversation with save/include consent disabled. The mixed request ran before the wire consent fix and recorded a memory conversation despite its false save flag. The browser check did not establish exact full-answer text equality in the rendered messages. Run IDs and browser observations are in the [qualification receipt](qualification.json).

## PublisherStudio receiver effects

| Signed operation | Readback |
| --- | --- |
| Create workbook in the open publication | A later signed inventory request found exactly one matching native object. The retrieved 3,348-byte XLSX reopened with the header Item/Quantity and the rows Squirrel/18 and Chipmunk/2. PublisherStudio persisted the creation receipt. |
| Convert image and retrieve output | The native job completed. FFprobe identified a 64 × 48 PNG, 180 bytes. |
| Convert audio and retrieve output | The native job completed. FFprobe identified one second of mono 8 kHz PCM in a 16,078-byte WAV. |
| Convert video and retrieve output | The native job completed. FFprobe identified one second of 64 × 48 H.264 in a 2,949-byte MP4. |

Each PublisherStudio result and the corresponding LocalGPT download had identical byte length and SHA-256. All three media previews matched their respective downloads. The [receiver receipts](receiver-effects.json) contain the object identifiers, native job readbacks, MIME types and complete hashes. An earlier independent pairing of the same packaged PublisherStudio also returned a 1,980-byte DOCX with its verified synthetic paragraph. Its separate identities and signed work are identified in the [Word receipt](qualification.json).

## Remaining coverage

The isolated LocalGPT advertised remote image, audio and video generation, but its runtime reported no configured interpreter, virtual environment or registered model. End-to-end generation followed by insertion, save/reopen and replay in PublisherStudio remains open. The workbook run covered creation and independent inventory while the editor was open. A process restart and signed replay were outside that run.

In the parallel consented learning trial, three eligible model routes did not emit a deferred Publisher action scoped to the goal. The operator-approved effects above therefore establish no model-attributed learning or promotion. The remote F00 variant with a prospectively frozen scenario and attachment was not exercised. This run used new QA profiles. The existing installed pair's expired trust remains a separate acceptance prerequisite.

The last Human Collaboration readback showed zero pending request cards at 16:43:15 UTC. The [original receiver report](../CAREFUL-CHIPMUNK-PUBLISHER-RECEIVER.md) and [source fixture receipt](../CAREFUL-CHIPMUNK-PUBLISHER-RECEIPT.json) identify the earlier persistence and replay tests. The sealed release ZIP and its application hashes appear in the [qualification receipt](qualification.json).
