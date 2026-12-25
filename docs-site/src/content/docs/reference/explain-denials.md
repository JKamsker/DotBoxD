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

If your host uses a shared capability policy, call `ExplainInstallAsync` on the `PluginSession` instead, so
its session is checked too.

Three things only show up in a real install: compiler failures, a session's install limits, and a plugin id that
another session already owns. The report also does not include capabilities you withdraw later with
`SandboxHost.RevokeCapability`. Each call costs about as much as preparing the package, so do not offer it to
plugins.

For a module without a package, use `PluginInspection.Explain(module, bindings, policy)`.

### Why was one call denied?

A shared policy can deny a single call because of its resource or action. `CapabilityAuthorizer.Explain`
takes the same arguments as `Authorize` and names the check that failed. A binding that checks no resource of
its own is authorized with its binding id as the resource and `invoke` as the action, so pass those two values
for it.

| `Reason` | Meaning |
| --- | --- |
| `SessionMissing` | No host session was supplied. |
| `IdentityMismatch` | The session belongs to another plugin id or version. |
| `PolicyNotCurrent` | The policy was revoked or replaced. |
| `NotRequested` | The plugin never requested the capability. |
| `NotGranted` | No grant covers the capability. |
| `GrantExpired` | Every grant that covers it has expired. |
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
parameters. Sending messages needs both grants above, because that binding is asynchronous. Grants that need
parameters, such as `file.read`, can only be explained in a host.

The tool knows only the built-in bindings. If the package calls bindings of your own host, it reports
`E-CALL-UNKNOWN`; use `ExplainInstallAsync` in that host instead.

| Exit code | Meaning |
| --- | --- |
| `0` | Accepted. |
| `1` | Rejected. The report says why. |
| `2` | Wrong arguments, or a file that is not a valid package or module. This includes a package with an inconsistent manifest. |

Positions such as `(44:22)` are the line and column in the file you passed.

`--json` writes one object with `schemaVersion: 1`, `moduleId`, `accepted`, `diagnostics`, `capabilities`,
`bindings`, `execution`, `functions` (the lowered operations of each function) and `operationsTruncated`. A
failure with exit code `2` has only `schemaVersion` and `error`.

## Where each part belongs

If you are starting a new extension system, split it into three projects:

| Project | Owns | Start with |
| --- | --- | --- |
| Contracts | Service interfaces, event types and host binding interfaces shared by both sides | [Services](/concepts/services/) |
| Host | Implementations, policies, grants, and the explanations on this page | [Host bindings](/concepts/host-bindings/) |
| Plugin | Service calls, event pipelines and kernels | [Event pipelines](/concepts/event-pipelines/) |

[Getting started](/getting-started/) builds a first version.
