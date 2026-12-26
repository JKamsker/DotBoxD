---
title: 'Consumer testing kit'
description: 'Public deterministic test primitives for RPC, sandbox bindings, audit, and contract compatibility.'
---

DotBoxD ships its test seams as public primitives. Consumer tests do not need real sockets, copied
internal channels, or reflection into a host.

| Scenario | Public primitive |
|---|---|
| End-to-end RPC without sockets | `InMemoryRpcChannel.CreatePair(capacity)` |
| Delay, cancellation, timeout, disconnect, and send failure | `FaultInjectingRpcChannel` operation hook |
| Truncated or otherwise malformed outbound frames | `FaultInjectingRpcChannel` send transform |
| Sandbox quota and capability assertions | a hand-written `BindingDescriptor` plus a restrictive `SandboxPolicy` |
| Audit assertions | `InMemoryAuditSink.Events` and `EventsWritten` |
| Generated contract compatibility | `RpcContractManifest.Diff` and `EnsureCompatibleWith` |

## Deterministic RPC and malformed responses

Create a pair and wrap either endpoint. Operation numbers start at one independently for send and
receive, so a fault plan is replayable:

```csharp
var (serverChannel, rawClientChannel) = InMemoryRpcChannel.CreatePair(capacity: 4);
var clientChannel = new FaultInjectingRpcChannel(
    rawClientChannel,
    beforeOperation: (operation, number, cancellationToken) =>
        operation == RpcChannelOperation.Receive && number == 2
            ? ValueTask.FromException(new TimeoutException("planned timeout"))
            : ValueTask.CompletedTask,
    transformSend: (frame, number, cancellationToken) =>
        number == 3
            ? ValueTask.FromResult(frame[..Math.Max(0, frame.Length - 1)])
            : ValueTask.FromResult(frame));
```

Each wrapper counts its own operations. A pre-cancelled call leaves the next operation number
available. Cancellation during a hook or send transform consumes that number and stops the call
before it reaches the inner channel. To delay every seventeenth send across multiple connections,
keep the counter outside the wrapper.

Dispose either endpoint to model disconnect. Use a small capacity and a stalled peer for
bounded-queue behavior. Return a new or truncated view from the transform and leave the original
pooled memory untouched.

## Recording sandbox audit and fake bindings

`InMemoryAuditSink` is thread-safe and returns owned snapshots. Configure it through the normal host
builder, execute, then assert exact effect, capability, error, byte, and run-summary fields. For host
behavior, add a narrow `BindingDescriptor` whose delegate returns fixed values or throws a planned
exception. See [Host bindings](/concepts/host-bindings/#explicit-binding-route) for the full
descriptor example. Keeping the fake behind the same public binding boundary also tests capability,
effect, and cost enforcement.

## Contract compatibility assertions

Save the generated manifest once, review the file and keep it with your tests. Replace
`IMyService` with an interface from the assembly that defines your contracts.

```csharp
using DotBoxD.Services.Generated;

var baseline = RpcContractManifest.Create(typeof(IMyService).Assembly);
File.WriteAllText("contracts.rpc", baseline.Serialize());
```

In CI, read the reviewed file before checking the current assembly. Keep baseline updates
separate from this check so a changed contract cannot overwrite its own reference.

```csharp
using DotBoxD.Services.Generated;

var previous = RpcContractManifest.Deserialize(File.ReadAllText("contracts.rpc"));
var current = RpcContractManifest.Create(typeof(IMyService).Assembly);
current.EnsureCompatibleWith(previous);
```

`Deserialize` accepts LF and CRLF files and preserves the format version. Malformed files raise
`FormatException`. A readable baseline with an unsupported version fails the compatibility check.

Use `current.Diff(previous)` to inspect individual changes. Additions are compatible. Removing a
method or changing a signature is breaking. For example, changing a string default from `null`
to `"null"` changes the signature. In a change's `Contract`, a slash separates the service from
the method. Literal slashes and percent signs within either name appear as `%2F` and `%25`.

When upgrading an older baseline, review any reported changes to `DateTime` or boxed defaults
and to strings containing commas, starting with `~`, or equal to `"null"`. Older signatures could
lose precision or combine distinct defaults. Methods that return a plain `Task` are also reported
once, because older signatures described the runtime's own `Task` type and differed between .NET
versions. Regenerate the baseline from the approved contracts after review. Endpoints that compare
fingerprints with each other must upgrade together when signatures change like this.

Use `Fingerprint` when you need an exact snapshot match, including additions.
