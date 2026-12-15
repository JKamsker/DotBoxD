# Shared plugin capability policy

This preview implements Linux and Windows worker paths in [#1609](https://github.com/JKamsker/DotBoxD/issues/1609).
It uses the peer, transport, verifier, metering and isolation boundaries tracked in
[#670](https://github.com/JKamsker/DotBoxD/issues/670). It has not had an independent security
review. Do not rely on it for production isolation between hostile tenants.

## Choosing the boundary

| Deployment | Dependencies and trust |
| --- | --- |
| IR only | Use the existing kernel host with trusted bindings. Import data, validate it and enforce fuel and time limits. |
| Hybrid worker | Run the trusted .NET 10 broker with Pushdown.Services, Hosting.Http and Isolation. Give the worker only its private stdio pipes, runtime and plugin dependencies. |
| Older application | Run the .NET 10 host in a separate trusted process. Connect the application over an authenticated transport, for example a private, access-controlled named pipe using the existing Pushdown helpers. Authorize the application independently. |
| Existing trusted RPC | Leaving capability options unset keeps existing peer behavior. Services and Kernels have no dependency on the OS launcher. |

The broker trusts its own binaries, filesystem administrators, policy inputs, credentials, DNS
configuration and the operating system. Never load a worker's assembly into the broker for
discovery. Only send the **data** describing a restricted module to the IR importer. Do not
accept a caller's policy, session, credential, runtime mode or list of trusted types.

## Host setup

1. Read the manifest's requested permissions. Select an administrator-approved subset for one
   host-assigned plugin ID and version. Publish both with `CapabilityPolicyStore.Publish`.
   Inspect the immutable requests and grants with `TryGet`. A request alone grants nothing.
2. Open a `CapabilitySessionLease` with `OpenSession`. Keep it alive for the connection.
   Create `CapabilityBrokerContext` with that session, the returned policy, resource limits
   and a bounded sink such as `CapabilityAuditBuffer`. Share a long-lived `CapabilityBroker`
   between sessions for usage and rate accounting.
3. Create a private directory per plugin, writable only by the broker. Pass its absolute path
   to `WorkerCapabilities`. Give the worker no mount of this directory or its ancestors.
4. Construct `WorkerSupervisor` with its default fail-closed backend or an explicitly reviewed backend, then launch through `WorkerSupervisor.StartAsync` with a fresh `WorkerIpcAuthenticator`, the
   session, an absolute executable and an explicit allowlist. Open the RPC channel once via
   `worker.OpenRpcChannel(context.Session)`. Provide `IWorkerCapabilities` with the service's
   `CreatePeerOptions()`. Use one peer and one trusted service instance per lease.
5. The generated proxy can read and write text or bounded binary data, GET and submit a JSON module. The submission gateway
   accepts at most 64 KiB of UTF-8 IR and exposes just the three broker bindings. It imports,
   prepares and executes a metered `main` returning a string. No recursive submission binding
   exists. An IR-only host can register the same descriptors with `CreateBindings()` and use
   `CreateSandboxPolicy()` and the same session in `SandboxExecutionOptions`.

The [runnable sample](../../../samples/CapabilityBroker/Program.cs) contains the grants and wiring.
The public policy primitives are in DotBoxD.Capabilities so Services and Kernels can consume them
independently. The worker contract and adapters live in Pushdown.Services because they need
both stacks. A host can hand-write a dispatcher, implement `ICapabilityMetadataDispatcher`, use
`InboundCapabilityResolver`, or build explicit binding descriptors. No generated member is
required for resource authorization.

## Permission checks

| Operation | Required scope |
| --- | --- |
| Worker RPC and IR methods | `broker.read`, `broker.write` or `broker.get` on resource `worker`, with the exact wire method action such as `read`, `readBytes`, `write`, `writeBytes` or `get`. |
| Worker IR submission | `kernel.execute` on `worker` with action `execute`. Async bindings also require `dotboxd.runtime.async`. |
| Storage | `file.read` or `file.write` on an exact host-owned file or a private directory followed by `/*`, with action `read` or `write`. Only a portable leaf name crosses the wire. Binary RPC requires `readBytes` or `writeBytes` at the method level and the same underlying file grant as text. |
| HTTP | `net.http.get` with action `get` on the exact HTTPS authority including any nondefault port. Numeric addresses and non-global destinations additionally require `net.http.get.ipLiteral` and `net.http.get.privateNetwork` respectively on that authority. |

File grants are matched by `CapabilityResourcePaths`, which the storage broker and the IR file
bindings share, so both reach the same decision. Separators are normalized to `/`, Windows
compares case-insensitively and other systems ordinally, a `/*` grant covers every descendant of
its directory, and the bare `*` never matches a file. The storage broker also requires the path to
be canonical and applies the portable-name rules used for worker names to every segment beneath
the grant directory on every platform. That rejects alternate data streams, reserved device names
such as `CON` or `COM1.log`, trailing dots or spaces, control characters and dot segments. Names
starting with `~dotboxd-tmp-` are reserved for in-flight writes.

HTTP grants and requests are canonicalized the same way by the broker and the safe HTTP bindings.
The host is compared in the lower-case IDNA ASCII form that DNS resolution uses, so a Unicode
grant matches its punycode request and the reverse. Characters that IDNA maps to ASCII, such as
the long s, resolve to the same name, while distinct labels such as a dotless i stay distinct.
Numeric hosts use the URI parser's canonical form, an explicit port equal to the scheme default
matches a grant without one (`host:443` and `host`), and names with a trailing dot are rejected.
| Other RPC services | `[RpcMethod(CapabilityId = "...")]` or a resolver selects the permission. Resource is the service name or nested instance ID, action is the wire method name. An additional authorizer must also approve when configured alongside policy. |
| Outbound callbacks on a policy-bound peer | `rpc.callback` on the service or instance ID with the wire method as action. Each peer has a separate instance registry. |
| Host service IR adapters | `[HostCapability]` or `[HostBinding]` declares the effect and capability. Shared policies must grant `invoke` on the binding ID. The implementation must separately check the business object. |
| Installed kernels | `kernel.install` and `kernel.execute` on the plugin ID with actions `install` and `execute`. The ID and module version must match. |
| Event delivery | `event.subscribe` on the event with action `subscribe`. Local terminals also need `event.project` and `event.callback` on the event with actions `project` and `callback`. |

A grant without actions permits any action. Avoid wildcard grants for untrusted code.
Unknown RPC methods and absent metadata fail closed under the shared policy. An implementation
must authorize its own concrete resources before doing I/O. Use domain-specific operations
where practical. Even an approved GET endpoint can receive sensitive data encoded in a URL.
Keep credentials inside the trusted service and exclude request payloads, query strings, paths,
raw exception messages and response headers from worker diagnostics.

## Updates, accounting and failure behavior

Publishing increments the version and cancels the previous snapshot. Revoking marks the current
version unavailable. Store-issued policy tokens distinguish stores even for identical IDs and
version counters. Closing a lease invalidates only its session. A static, manually constructed
snapshot has no store lifecycle. Use the store where immediate revocation is required.

Shared identity, version, grants, actions and expiry participate in the kernel policy hash.
Admission checks current session state on every run including prepared plans. Grant expiry uses
real UTC time, independent of the IR logical clock. Expiry is checked at admission and again
after admission, scope-lock and DNS waits, immediately before the file is opened or the request
is sent. In-flight work may finish across an expiry. Explicit revoke and replacement signal
cancellation, start peer teardown, terminate the worker and revoke registered kernels. This
removes kernel subscriptions, releases nested services and cancels cooperative producers.
Policy-bound callbacks recheck the declared event and its grants before delivery. Pending pushes
and result requests receive cancellation on revocation. A result returned after cancellation is discarded.
Await peer disposal and worker exit for teardown completion. A completed write or a sent HTTP
request cannot be undone. Host implementations must honor cancellation.

`WorkerSupervisor.GetUsage(pluginId)` samples CPU time, resident bytes and process count for the
live Linux worker tree including bubblewrap. On Windows the CPU time and process count cover
the job and resident bytes reflect the primary process working set. It returns null during teardown, when the tree
changes during sampling or when procfs is unavailable. Shared memory can count more than once.
These live counters are for observation. Use cgroup accounting for aggregate enforcement.
A custom `IWorkerIsolationBackend` can construct a `WorkerProcess` with its own measurement
callback and an isolated process with redirected standard streams.

`CapabilityBroker.GetUsage` reports broker bytes, active operations and the most recently committed storage
totals. HTTP includes request and response metadata. HTTP uses a rolling one-minute admission
budget per plugin. `CapabilityBroker` gives its HTTP and storage brokers one
`CapabilityOperationAdmission`, so `MaxConcurrentOperations` bounds a plugin's HTTP and storage
operations together. A host composing `CapabilityStorageBroker` itself can share an admission
instance the same way or give each broker its own to bound them separately.
Excess operations fail at admission. Admitted writes wait for the scope lock within their deadline.
One broker process must own each private root because quota locks are process-local. Overlapping
writable directory grants share the outermost root's lock and byte and file-count limits.

Private roots are bound to one plugin by `CapabilityStorageRootRegistry`. `WorkerCapabilities`
registers its root, and the storage broker claims the directory of every `/*` grant it uses. A
root that equals, contains or lies inside another plugin's root is rejected, an exact-file grant
inside another plugin's root is denied, and every operation must resolve inside the plugin's
claimed root. Roots are compared by the path the operating system reports for a pinned handle,
so case, short-name and separator variants of one directory are recognized. `Shared` is the
process-wide default. A host can pass its own registry to the brokers.

Storage pins every directory component by handle without following links and then opens,
creates, renames and deletes children relative to the pinned directory: `openat`, `statx`,
`renameat` and `unlinkat` on Linux, and `NtCreateFile` with a root handle,
`FILE_OPEN_REPARSE_POINT` and an in-place rename on Windows. A directory that is converted into a
junction or replaced by a link after pinning therefore cannot redirect an operation. Windows
leases deny delete sharing so leased components cannot be renamed. They do not deny write sharing,
because a reparse point can be set with `FILE_WRITE_ATTRIBUTES`, which share modes do not
restrict. Roots and their ancestors must not be links. Both platforms use exclusive temporary files
and atomic replacement. Other platforms reject broker storage operations. Write audits count
committed bytes only. Quota scans never traverse links, junctions or special files. Each counts as
one stored file of zero bytes, and brokered reads or writes of it are rejected. A planted link
cannot redirect accounting or block later writes.

The IR `file.readText` and `file.writeText` bindings use the same pinned-directory primitives.
They open the granted root without following its final component, while its ancestors remain
trusted host configuration. They open each directory below it relative to its pinned parent, and
read, create and rename the leaf relative to the pinned directory. A no-overwrite write uses a
rename that refuses an existing target.

Regular files with more than one hard link are rejected for brokered and IR reads and writes on
both platforms. The check uses the link count of the opened handle, or of the target just before
the rename. A hard link to a file outside the root therefore cannot expose or replace it. Quota
scans count hard-linked files at their full size, which can over-count but never hides bytes.

A crash can leave a temporary file. Quota scans include it until the host calls
`CapabilityStorageBroker.ReconcileAsync` or `CapabilityBroker.ReconcileStorageAsync`. These remove
temporary files from the policy's writable roots under each root's writer lock and recompute
stored usage. Delete retired data according to host retention policy. Binary streaming,
distributed quota coordination and host-managed credential services are separate extensions.

The audit buffer drops its oldest entry at capacity and bounds its diagnostic text fields.
Decisions include an operation, redacted resource, plugin ID, policy version, correlation ID,
timestamp, outcome and observed bytes or duration when available. Bound downstream sinks too.
Broker audit reasons are `granted`, `denied: <fixed reason>`, `failed`, `cancelled` (the
caller's token), `timed out` (the operation deadline) or `revoked`. `Allowed` is true only for a
completed operation. Failures never include exception text, paths, URIs or payloads. A sink
should not throw. If it does, the broker drops the event so it does not replace the
operation's result or exception.

Default DNS lookups for brokered and IR HTTP are limited to 16 in flight per process.
Cancellation releases the caller at once, but on Linux `getaddrinfo` cannot be interrupted. An
abandoned lookup keeps its thread and its slot until the resolver returns. Further lookups wait
for a slot within their own deadline. A custom `SafeDnsResolver` is not limited.
Worker RPC uses a finite dispatch queue,
a frame size cap and an inbound frame rate cap. It accepts unary calls and cancellation.
Use the normal authenticated peer for streaming services.

## Isolation support

| Platform | Status |
| --- | --- |
| Linux x64 and arm64 | Preview. Requires non-root execution, user and PID namespaces, procfs, bubblewrap with `--disable-userns` and `--size`, util-linux prlimit, libseccomp.so.2 and compatible system policy. CI exercises Linux x64. |
| Windows 10 version 1709 and newer | Preview. Uses an AppContainer with no network capabilities, temporary ACL grants for the explicit read/write paths, an inherited-handle allowlist and a Job Object for process-tree membership, process, memory and CPU limits. The host must run under an account allowed to create AppContainer profiles and modify the granted paths' ACLs. |
| Other platforms | Unsupported. No ordinary process fallback. |

The Linux backend creates new user, PID, network, IPC, mount and UTS views, drops capabilities,
disables nested user namespaces and filters process creation while allowing runtime threads.
It supplies a private procfs and devices, library paths, prlimit and a 16 MiB temporary filesystem.
The operator must review the contents of all mounts, including system library trees. Never bind
home directories, management sockets, credentials or shared writable scratch. Use the smallest
runtime distribution practical. Leave network isolation and startup authentication enabled.
The challenge binds one launch to a plugin identity and policy version. The worker knows its
own startup secret. The private pipe pair and host session determine authority.

The Windows backend launches the worker with an AppContainer package SID and no network
capabilities. It adds grants for explicitly listed local paths and removes only that worker's
entries on exit. Existing OS permissions for AppContainers still apply. Keep the directory
hierarchy under host control, exclude reparse points, and use one supervisor process for
shared dependency directories. After a host crash, check for orphaned profiles and ACLs.
Standard input, output and error are the only inherited handles. Windows assigns the process
to a Job Object at creation. The job bounds active processes, total committed memory and
user-mode CPU time, and kills remaining descendants on primary exit or stop. The optional Windows
child-process policy is not enabled because it prevents some legacy Win32 images from
initializing with redirected handles. The process count is a ceiling. Local policy can still
deny child creation. Windows ACL propagation and administrator policy remain
deployment concerns, so inspect the granted paths and run the adversarial isolation suite on
every supported Windows image before enabling hostile multi-tenant use.

The Windows isolation tests exercise host-secret filtering, cross-worker reads, unlisted files,
host named pipes, loopback connections, protected paths, lease cleanup and process limits.
CI runs the authenticated sample and the isolation tests in the same job on each operating
system. The Linux tests include two live workers with separate private mounts, process
creation restrictions, lifetime enforcement, crash recovery and usage accounting.

On Linux, CPU time and virtual address space are per process. Linux nproc counts tasks by real UID and
can interact with other workloads. It is not a per-plugin cgroup. Set a .NET GC heap limit
and leave room for runtime reservations. For aggregate resource containment deploy the broker
and workers under appropriate cgroup and service-manager limits. The supervisor starts a
wall-clock deadline at launch, limits authentication to ten seconds and kills the process tree
on cancellation or stop. A crash ends the session's transport. The host chooses whether to
restart, with a new authenticator and lease. Use `StopAsync` or `StopAllAsync` for shutdown.
Drain stderr into a bounded, untrusted diagnostic sink if needed. Avoid logging its contents
verbatim. Unsupported systems, invalid limits, failed namespace setup and rejected proofs
must stop startup.
