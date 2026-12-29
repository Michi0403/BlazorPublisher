# LocalGPT package cache

PublisherStudio does not own duplicate source for LocalGPT shared contracts or release tooling.

- `LocalGPT.WireProtocolVersion` is consumed as the authoritative DLL-backed NuGet package produced by LocalGPT.
- `LocalGPT.ReleasePackaging` is consumed as the authoritative .NET tool package produced by LocalGPT. It provides native release helpers plus the managed PDF merge/optimization commands used by documentation builds.

`build/Ensure-ReleasePackagingPackage.ps1` searches an explicitly configured LocalGPT repository, `LOCALGPT_REPOSITORY`, a sibling `LocalGPT` checkout, the per-user `LocalGPT/NuGet` cache, and finally the matching asset from the latest LocalGPT release. It never builds `LocalGPT.ReleasePackaging` source inside PublisherStudio.

For release builds, `build/Ensure-WireProtocolPackage.ps1` prefers an explicitly selected file or URL. Otherwise it looks for the completed LocalGPT handoff under `packages/release` and the LocalGPT protocol and release outputs. A loose development pack in `packages` can only be used for a release with a matching expected SHA-256. An explicit repository with no usable package fails with setup guidance. Without a local producer, the default online source is the corresponding package from LocalGPT's latest GitHub release. See the [cross-platform handoff](../RELEASE.md#shared-1-wire-release-package) for offline builds and coordinated releases.

The package cache is transient build input. Generated/downloaded `.nupkg` files remain ignored by Git.
