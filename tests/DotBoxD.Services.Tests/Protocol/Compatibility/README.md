# Wire compatibility tests

The policy these tests enforce is in
[`docs-site/src/content/docs/reference/compatibility.md`](../../../../docs-site/src/content/docs/reference/compatibility.md).

## Live N/N-1 peers

`PreviousReleasePeerTests` runs calls between current code and a pinned published release, in both
directions. `tests/DotBoxD.Services.Tests.PreviousRelease` compiles the shared peer in
`tests/DotBoxD.Services.Tests.GeneratedFixtures/Compatibility` against those packages, and
`PreviousReleasePeer` loads the result into its own `AssemblyLoadContext`.

Every green push to `main` publishes a package, so the pin does not follow each one. Move
`PreviousDotBoxDVersion` in `DotBoxD.Services.Tests.PreviousRelease.csproj` after each tagged release, and
after a change to protocol code has been published. To try another version once:

```
dotnet test tests/DotBoxD.Services.Tests -p:PreviousDotBoxDVersion=0.1.0-ci.5510 --filter "FullyQualifiedName~Protocol.Compatibility"
```

If these tests fail after a protocol change, the change breaks deployed peers. Give it a new wire
version; do not move the pinned version forward to make the tests pass.

## Frozen frames

`PreviousPackageWireFixtureTests` holds exact frames written by the published
`DotBoxD.Codecs.MessagePack` `0.1.0-ci.5510`, produced in a separate console project by calling
`MessageFramer.FrameMessage` with `MessagePackRpcSerializer`:

- Request 42: service `Calc`, method `Add`, instance `instance-7`, payload bytes 1, 2, 3.
- Response 42: success, payload byte 42.
- Error 42: message `Denied`, type `PolicyDenied`, no payload. A stream error differs only in its type byte.
- Stream frames 42, from `MessageFramer.FrameToPayload`: item 1, 2, 3; complete; credit 4; cancel.

`RpcProtocolNegotiationTests` pins the cancel frame and the negotiation preamble. Never regenerate any
of these from the code under test. A new wire version keeps them and adds its own.
