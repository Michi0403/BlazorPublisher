# PublisherStudio 5.3.2 candidate

## Closed in source and isolated tests

- AI Assist distinguishes a Council reply from verified workbook delivery. A missing editor has recovery instructions and a link that opens the editor separately.
- An optional exact worksheet name travels separately from the publication element title. Only peers advertising support can use it. If that capability disappears, the request stops until the operator clears the field or reconnects.
- Both approval surfaces check for an unavailable explicit editor before sending a new protected workbook or transcript for execution. The original request stays pending. Known receipts can still be reconciled after a restart. Execution retains the existing target, authorization and input checks.
- Notifications report the outcome after approval. Errors and pending operations stay distinct from successful creation, and raw provider details stay out of the notification.
- Includes 5.3.1 saved-key renewal with MFA and the earlier verified workbook Goal status improvements.

## Partial

Installed 5.3.0 accepted an exact request while the original editor was gone. Its green approval message concealed an execution failure. The candidate tests cover stale targets, notification states, signed approval controls, duplicate replay, restart, recovery after a crash, Story and PNG bytes, and saved trust. Installed 5.3.2 with LocalGPT 8.4.2 still needs ordinary UI testing, signed trained-media delivery and release packaging.

## Deferred

Distributed builds and signing are proposed for a later version. The [paired design](https://github.com/Michi0403/LocalGPT/blob/codex/localgpt-8.4.2/docs/architecture/peer-builds-plan.md) leaves local builds available and keys on the signing hosts.
