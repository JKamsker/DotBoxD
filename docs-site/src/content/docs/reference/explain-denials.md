---
title: Explain a denied plugin
description: Find out why a plugin package is rejected, which capability is missing, and which backend its kernel starts on.
---

A host rejects a plugin when its policy does not cover what the plugin's kernel does. The plugin only
learns that it was denied. These tools tell the **host's operator** why, without installing or running
anything.

## In your host

`PluginServer.ExplainInstallAsync` runs an install's package and policy checks with your host's bindings and policy:

```csharp
using DotBoxD.Plugins.Inspection;

var inspection = await server.ExplainInstallAsync(package, policy);
if (!inspection.Accepted)
{
    foreach (var diagnostic in inspection.Diagnostics)
    {
        logger.LogWarning("{Code}: {Message}", diagnostic.Code, diagnostic.Message);
    }

    foreach (var capability in inspection.Capabilities.Where(c => !c.Decision.Allowed))
    {
        logger.LogWarning("{Id}: {Reason} {Detail}",
            capability.Decision.CapabilityId, capability.Decision.Reason, capability.Decision.Detail);
    }
}
```

| Property | What it tells you |
| --- | --- |
| `Accepted`, `Diagnostics` | The outcome of these checks, and the diagnostics an install would throw for them. |
| `Capabilities` | Every requested or required capability, the bindings that need it, and why it is granted or denied. |
| `InstallPermissions` | With a shared capability policy: the permissions the install itself needs, such as `kernel.install` and `event.subscribe`. |
| `Bindings` | Host bindings an entrypoint can reach, with their cost model. |
| `Limits` | The policy's resource limits. |
| `Operations` | The lowered kernel, one entry per statement and expression. Positions refer to the module's own JSON, not to the C# source. |
| `Plan` | The prepared plan when the package is accepted. |

If plugins install through a `PluginSession`, call `ExplainInstallAsync` on that session, so its identity and its
shared capability policy are checked too.

Two things only show up in a real install: a session's install limits, and a plugin id that another session
already owns. A compiler failure shows on the first run that needs the compiled entrypoint.

Wiring an installed kernel to its event, as `InstallAndWireAsync` does, checks more. For example, the event must be
registered, a result hook must return the type of the event's `[Hook]`, and the package must declare the
`[Capability]` of each event property it receives. Generated packages declare them. A missing one fails with
`DBXK044`.

Each call costs about as much as preparing the package, so do not offer it to
plugins.

For a module without a package, use `PluginInspection.Explain(module, bindings, policy)`. With a shared
capability policy, pass the session as the fourth argument.

### Why was one call denied?

A shared policy can deny a single call because of its resource or action. `CapabilityAuthorizer.Explain`
takes the same arguments as `Authorize` and names the check that failed. Pass the resource and action that the
call checks:

| Call | Resource | Action |
| --- | --- | --- |
| Host message | The target id | `send` |
| Method of a root `[RpcService]` with `[RpcMethod(CapabilityId = "...")]` | The service name | The method's wire name |
| Method of a nested service, called over RPC | `{parent resource}/{nested service name}` | The method's wire name |
| Method of a nested service, called from a kernel | The binding id | `invoke` |
| Binding that sets `AuthorizesCapabilityResource` | What the binding passes to `AuthorizeCapability` | The same |
| Any other binding | The binding id | `invoke` |
| File or HTTP | `null` | `null` |

For a service method, use the capability id of its `[RpcMethod]`. If `[HostCapability]` names another one, a kernel
needs both, so explain that one too, with `null` for resource and action.

File and HTTP calls match paths and URLs with their own rules. With `null` the answer only covers whether the
capability is granted at all, so compare the path or URL with the grant yourself. A binding that calls
`SandboxContext.RequireCapability` also needs a grant without resource and action limits.

| `Reason` | Meaning |
| --- | --- |
| `SessionMissing` | No host session was supplied. |
| `IdentityMismatch` | The session or package has another plugin id or version than the policy. |
| `PolicyNotCurrent` | The policy was revoked or replaced. |
| `NotRequested` | The plugin never requested the capability. |
| `NotGranted` | No grant covers the capability. |
| `GrantExpired` | A grant covers the call, but it has expired. |
| `ResourceNotGranted` | It is granted for other resources. |
| `ActionNotGranted` | It is granted for this resource, but for other actions. |

`Detail` lists what the policy grants instead. **Do not send it to the plugin:** it reveals your policy. The
error a plugin sees stays generic. An explanation is a report, so never use it to authorize a call.

### Which backend runs it?

`PluginInspection.ExplainExecution(plan, entrypoint, options, runCount)` says whether a run starts
interpreted or compiled, and why: a warm-up threshold, an asynchronous binding, debug tracing, or a missing
compiler. Pass `compilerAvailable: false` if your host has no compiler. It describes in-process runs with the
built-in selector, and a compiled start can still fall back if compilation fails.

## On the command line

From a clone of the repository:

```sh
dotnet run --project tools/DotBoxD.Cli -c Release -- explain package.json
dotnet run --project tools/DotBoxD.Cli -c Release -- explain package.json --grant host.message.write --grant dotboxd.runtime.async
```

Create `package.json` in the plugin with `PluginPackageJsonSerializer.Export(package)`. The tool never loads
plugin assemblies. It starts with every capability denied, and each `--grant <capability>` adds one, without
parameters. A bare module is rejected for a grant it cannot use: a wildcard that matches none of its
capabilities, or an id that no built-in binding uses. Sending messages needs both grants above, because that binding is asynchronous. Grants that need
parameters, such as `file.read`, can only be explained in a host.

The tool knows only the built-in bindings. If the package calls bindings of your own host, it reports
`E-CALL-UNKNOWN` once the capabilities it requests are granted; use `ExplainInstallAsync` in that host instead.

| Exit code | Meaning |
| --- | --- |
| `0` | Accepted. |
| `1` | Rejected. The report says why. |
| `2` | Wrong arguments, or a file that is not a valid package or module. This includes a package that fails the import checks, for example because its manifest and module ids differ. Also used when the report cannot be written. |

Positions such as `(44:22)` are the line and column in the file you passed.

`--json` writes one object with `schemaVersion: 1`, `moduleId`, `accepted`, `diagnostics` (at most 100),
`diagnosticsTruncated`, `capabilities`, `bindings`, `execution`, `functions` (the lowered operations of each function) and `operationsTruncated`. A
failure with exit code `2` has only `schemaVersion` and `error`. The entries look like this:

```json
{
  "diagnostics": [{ "code": "E-POLICY-CAP", "message": "...", "severity": "error", "position": null }],
  "diagnosticsTruncated": false,
  "capabilities": [{
    "id": "host.message.write", "allowed": false, "reason": "notGranted", "detail": "...",
    "requested": false, "required": true, "bindings": ["host.message.send"]
  }],
  "bindings": [{
    "id": "host.message.send", "requiredCapability": "host.message.write",
    "baseFuel": 5, "perByteFuel": 0, "maxCallsPerRun": 100, "isAsync": true
  }],
  "execution": [{
    "entrypoint": "Handle",
    "firstRun": { "mode": "interpreted", "reason": "..." },
    "warmRun": { "mode": "interpreted", "reason": "..." }
  }],
  "functions": [{
    "id": "Handle",
    "operations": [{ "kind": "call", "name": "host.message.send", "depth": 1, "position": { "line": 44, "column": 22 } }]
  }]
}
```

`execution` is filled only for an accepted input. It assumes a host that runs kernels in Auto mode with the
default threshold, whatever mode the manifest names.

## Where each part belongs

If you are starting a new extension system, split it into three projects:

| Project | Owns | Start with |
| --- | --- | --- |
| Contracts | Service interfaces, event types and host binding interfaces shared by both sides | [Services](/concepts/services/) |
| Host | Implementations, policies, grants, and the explanations on this page | [Host bindings](/concepts/host-bindings/) |
| Plugin | Service calls, event pipelines and kernels | [Event pipelines](/concepts/event-pipelines/) |

[Getting started](/getting-started/) builds a first version.
