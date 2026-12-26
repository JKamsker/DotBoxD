---
title: Compatibility and support
description: What each DotBoxD version number covers, how peers negotiate the wire version, and which versions are supported.
---

DotBoxD is pre-1.0. Package versions follow SemVer, and `0.x` releases may still change the public
API. A change to the reviewed [API baselines](https://github.com/JKamsker/DotBoxD/tree/main/docs/api-baselines)
is deliberate and belongs in the changelog. The wire and the persisted formats are
versioned separately from the packages, and from now on an existing version keeps its meaning.

## What each version covers

| Boundary | Identifier | Rule for changing it |
| --- | --- | --- |
| Wire: frame layout, message types and envelopes | `RpcProtocolOffer.CurrentVersion` (1) | DotBoxD assigns wire versions. A change that peers of an earlier published release cannot read needs a new one. |
| Optional protocol behavior | `SupportedFeatures` and `RequiredFeatures` | Applications assign the low 32 bits. The high 32 bits are reserved for DotBoxD, which uses none yet. Never reuse a bit for something else. |
| Codec | `CodecId` (1 for DotBoxD MessagePack) | A different payload format needs a different ID. IDs below 1024 are reserved for DotBoxD; applications assign the others. |
| RPC contracts | `RpcContractManifest` format 1 and its SHA-256 `Fingerprint` | Your contracts, your rule. [`Diff`](/reference/testing/) separates additions from breaking changes; a fingerprint only matches an identical contract, described by a DotBoxD version that writes signatures the same way. The changelog says when that changes. |
| Kernel language | `SandboxLanguage.CurrentVersion` | A host rejects modules that target another major version or a newer one. |
| Compiled kernels | Compiler, type system, effect analysis, canonicalizer, verifier and runtime identities | Compiled artifacts are a cache, not a portable format. An identity change invalidates them, and the host recompiles from validated IR. |
| Plugin and kernel JSON | [`schemas/v1`](/reference/schemas/) | Any change to the JSON contract needs a new schema version. Early `0.1.0-ci` packages still changed `v1` in place. Documents do not name their version, and a host rejects fields it does not know. |

After 1.0, a breaking change to the public API, the wire or a package format also needs a new major
package version.

## Wire version 1

Version 1 is what every published package already speaks: a little-endian total length (4 bytes), a
message ID (4), a message type (1), then the body. Peers do not need to negotiate to use it, and
peers that do nothing keep working exactly as before.

CI checks the version 1 promise in two ways:

- Current code and a pinned, recently published release call each other in both directions over a real
  connection. The calls cover requests, errors, cancellation, streaming both ways and service instances.
- Frames written by a published release are checked in. Current code must read them and write the same bytes.

## Negotiate before the first frame

Both endpoints can opt in to `RpcProtocolNegotiation.ExchangeAsync`. It runs on the connected stream
**before** you create a channel or start a peer:

```csharp
var offer = new RpcProtocolOffer
{
    MaximumVersion = 1, // What StreamConnection below speaks.
    MaximumFrameSize = 1024 * 1024,
    ContractFingerprint = RpcContractManifest.Create(typeof(IGameService).Assembly).Fingerprint,
};

var agreement = await RpcProtocolNegotiation.ExchangeAsync(stream, offer, ct: ct);

var channel = new StreamConnection(stream, maxMessageSize: agreement.MaximumFrameSize);
await using var peer = RpcPeer.Over(channel, new MessagePackRpcSerializer()).Start();
```

The other endpoint does the same with its own offer. The highest common version, the shared features
and the smaller frame limit win. The exchange throws `InvalidDataException` on both sides when there
is no common version, the codecs differ, a required feature is missing, or the contract fingerprints
differ. If one side sets a fingerprint, both must set the same one.

Framework types used as payloads are described by their public members, and a few of those, such as
`Matrix4x4`, differ between .NET versions. Leave the fingerprint out if such a contract spans versions.

Only offer wire versions that your channel speaks. If you send `Stream` or `Pipe` values, keep the frame
limit well above 64 KiB, because they travel in chunks of up to that size.

Close the stream after any failure, including a timeout. **Do not retry without negotiation**, because
that would let anyone on the path force a downgrade. The preamble is not authenticated either, so use
an authenticated stream such as `SslStream` when the network is not trusted.

A peer that does not negotiate cannot talk to one that does. An older peer reads the preamble as a
frame above the size limit and drops the connection before any call runs, so turn negotiation on for
both ends together. The packaged TCP and named-pipe transports do not negotiate.

A server that accepts many connections should run each exchange outside its accept loop and limit how
many are pending. Otherwise a client that connects and sends nothing holds up the others until the timeout.

`Encode`, `Decode` and `Negotiate` are public. Use them if you exchange the offers in your own
handshake instead of on the stream.

### Preamble layout

Each side sends 68 bytes, all integers little-endian:

| Offset | Field |
| --- | --- |
| 0 | `DBX1` (4 bytes) |
| 4 | Preamble format, `UInt16`, 1 |
| 6 | Minimum wire version, `UInt16` |
| 8 | Maximum wire version, `UInt16` |
| 10 | Reserved, `UInt16`, zero |
| 12 | Codec ID, `UInt32` |
| 16 | Supported features, `UInt64` |
| 24 | Required features, `UInt64` |
| 32 | Maximum frame size including the header, `Int32` |
| 36 | Contract fingerprint, 32 bytes, all zero when not set |

## Supported configurations

- Services, Capabilities, codecs and transports target `netstandard2.1`. All other runtime packages,
  including Kernels, Plugins, Pushdown and UI, need .NET 10.
- CI builds and tests on Linux and Windows, and publishes and runs a NativeAOT sample on Linux.
- macOS, Mono and Unity/IL2CPP are not part of CI. They are best effort. See the
  [Unity guide](/channels/unity-integration/) for what an IL2CPP build has to supply.

## Supported versions and deprecation

Before 1.0, only the latest published version receives fixes, including security fixes.

After 1.0:

- A public API marked obsolete stays for at least one minor release and 90 days, and is removed only
  in a major release. A security fix may have to restrict unsafe behavior sooner; the changelog will say so.
- The current major version receives security fixes. The previous major version receives critical
  security fixes for 90 days after the next one ships, as long as its .NET runtime is still supported.

Report vulnerabilities through the [security policy](https://github.com/JKamsker/DotBoxD/blob/main/SECURITY.md).
