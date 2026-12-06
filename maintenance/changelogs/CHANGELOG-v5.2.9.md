# PublisherStudio 5.2.9 · Careful Chipmunk

Draft intermediate release following [5.2.8 · Steady Stoat](CHANGELOG-v5.2.8.md).

## Receiving generated media

- Retrieve generated pictures, audio and video in the original publication and page. Closing the media dialog leaves the remote request running. Reopening it in the same editor session restores the retrieval action.
- Save the native object's identity, MIME type, length, SHA-256, observed dimensions or duration, and whether the sender supplied a matching digest. A replay selects the existing object. A conflicting delivery reports an error.

## Council routing and FFmpeg

- Preserve the selected host-qualified Council routes in order. A route that exceeds the wire limit reports a validation error before dispatch.
- Recheck FFmpeg after the configured executable changes. Failed probes can be retried. A hung encoder inventory probe times out, and cancelling a probe stops the owned child process.

The [receiver qualification record](../validation/CAREFUL-CHIPMUNK-PUBLISHER-RECEIVER.md) identifies which stages ran. Installed two-application approval, receiver execution and attributable NUTS learning remain open.
