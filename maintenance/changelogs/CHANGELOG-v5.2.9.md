# PublisherStudio 5.2.9 · Careful Chipmunk

Draft intermediate release following [5.2.8 · Steady Stoat](CHANGELOG-v5.2.8.md).

## Receiving generated media

- Retrieve generated pictures, audio and video in the original publication and page. Closing the media dialog leaves the remote request running. Reopening it in the same editor session restores the retrieval action.
- Save the native object's identity, MIME type, length, SHA-256, observed dimensions or duration, and whether the sender supplied a matching digest. A replay selects the existing object. A conflicting delivery reports an error.

## Council routing and FFmpeg

- Preserve the selected host-qualified Council routes in order. A route that exceeds the wire limit reports a validation error before dispatch.
- Recheck FFmpeg after the configured executable changes. Failed probes can be retried. A hung encoder inventory probe times out, and cancelling a probe stops the owned child process.
- The release bundle includes the packaging helper NuGet alongside the wire protocol package. Bundle validation requires both and checks the advertised file hashes.

The paired Windows trial exercised signed approvals, native Word and workbook creation, and FFmpeg image, audio and video downloads. Eighteen explicitly selected Council participants answered serially. Repeating an approved Word operation after receiver restart returned the original object. The reopened publication contained one copy. Receiver controls covered denial, offline and unregistered targets, a missing editor, cancellation during conversion and an FFmpeg failure. Generator-backed media insertion, broader installed acceptance and attributable NUTS learning remain open. [Release-stage checks](../validation/CAREFUL-CHIPMUNK-PUBLISHER-RECEIVER.md) · [Signed Council and receiver receipts](../validation/20261206-careful-chipmunk-remote-council/README.md) · [Restart and failure receipts](../validation/20261206-careful-chipmunk-receiver-restart/README.md)

The Windows x64 installer passed fresh installation, same-version update and an offline upgrade from publicly released 5.2.7 to 5.2.9. [Installer qualification](../validation/20261206-careful-chipmunk-installer-followup/README.md)
