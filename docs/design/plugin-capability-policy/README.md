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
   to `WorkerCapabilities`. Give the worker no mount of this directory or its ancestors. List the
   private roots in `WorkerSupervisorOptions.DeniedPaths`. The supervisor then rejects, for every
   backend, any worker path that equals, lies inside or contains one of them after links are
   resolved. A host that calls a backend directly can call `WorkerPathPolicy.EnsureNotDenied` itself.
   Hard links and other bind mounts of a private root are not detectable and remain host concerns.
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
| Other RPC services | `[RpcMethod(CapabilityId = "...")]` or a resolver selects the permission. Resource is the service name, action is the wire method name. An additional authorizer must also approve when configured alongside policy. |
| Nested RPC handles | A handle returned by an authorized call has the stable resource `{parent resource}/{nested service name}`, for example `Files/IFile`, or `Files/IFile/IStream` one level deeper. Grant `Files/*` to cover every handle created from `Files`. The peer records the scope when it issues the handle. A handle it never issued, including one from another peer, has no scope and is denied before lookup. |
| Outbound callbacks on a policy-bound peer | `rpc.callback` on the service or instance ID with the wire method as action. Each peer has a separate instance registry. |
| Host messages from IR | `host.message.write` on the target ID with action `send`. |
| Host service IR adapters | A method of an `[RpcService]` contract with `[RpcMethod(CapabilityId = "...")]` uses the RPC shape: that capability, resource = service name (`[RpcService(Name)]` or the interface name), action = wire method name (`[RpcMethod(Name)]` or the method name). One grant then authorizes the call over RPC and from IR when `[HostCapability]` names the same capability ID. Every other adapter must be granted `invoke` on its binding ID. The implementation must separately check the business object. |
| Other IR bindings | A binding that sets `BindingDescriptor.AuthorizesCapabilityResource` authorizes its natural resource and action with `SandboxContext.AuthorizeCapability`, as storage, HTTP and host messages do. Every other binding must be granted `invoke` on its binding ID. A grant without resource or action restriction satisfies any check. |
| Installed kernels | `kernel.install` and `kernel.execute` on the plugin ID with actions `install` and `execute`. The ID and module version must match the identity of the installing `PluginSession`, which the host binds with `PluginServer.CreateSession(CapabilitySession)`. A shared policy is accepted only through such a session. |
| Server extension calls | A shared-policy kernel runs only for a named caller session: the installing plugin, or a plugin ID that the installer's policy grants `kernel.invoke` with action `invoke`. A host-side `ServerExtension<T>()` proxy acts for the installer. |
| Event delivery | `event.subscribe` on the event with action `subscribe`. Local terminals also need `event.project` and `event.callback` on the event with actions `project` and `callback`. However a kernel is attached, a delivered event must match a manifest subscription. A manifest without subscriptions needs `event.subscribe` on the delivered event. |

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

A grant without actions permits any action. Avoid wildcard grants for untrusted code.
Unknown RPC methods and absent metadata fail closed under the shared policy. An implementation
must authorize its own concrete resources before doing I/O. In IR, `SandboxContext.GetCapability`
needs a grant without resource or action restriction. A binding that checks its own resource
uses `GetCapabilityForResource`, which only admits the operation, then `AuthorizeCapability`.
Use domain-specific operations
where practical. Even an approved GET endpoint can receive sensitive data encoded in a URL.
Keep credentials inside the trusted service and exclude request payloads, query strings, paths,
raw exception messages and response headers from worker diagnostics.

Never select a policy from a package manifest or another plugin-supplied value. Bind the
authenticated connection's session to its peer and plugin session instead. `RpcHost.Listen`
rejects listener options that carry a capability session or policy, because every connection
would share them. Use the overload with a per-connection options factory. It receives the
accepted channel and can authenticate it before returning options bound to that party.
`RpcPeer.Over` rejects options whose session differs from the session of an
`IAuthenticatedRpcChannel`. `WorkerProcess.OpenRpcChannel` returns such a channel.

## Updates, accounting and failure behavior

Publishing increments the version and cancels the previous snapshot. Revoking marks the current
version unavailable. Both become visible atomically under the store lock, so a replaced or
revoked snapshot never authorizes once the store shows its successor. Token callbacks then run
outside the lock. Each store stamps its snapshots with `CapabilityPolicyStore.IssuerId`. Kernel
policy hashes and cached plans include it, so stores with identical IDs and version counters
never share a plan. Closing a lease invalidates only its session. The store is optional: a host
can build a `CapabilityPolicy` with its own `RevocationToken` and open sessions with
`new CapabilitySessionLease(policy)`, or set `CapabilitySession.PolicyToken` directly.
Cancelling the token revokes that snapshot. A snapshot without a cancelable token cannot be revoked.

Shared identity, version, issuer, grants, actions and expiry participate in the kernel policy
hash. Admission checks current session state on every run including prepared plans. Grant
expiry uses real UTC time, independent of the IR logical clock. Authorization reports the
matched grant's expiry. An RPC call admitted before expiry is cancelled at expiry, including its
handler, response stream or `IAsyncEnumerable` and the producer behind it. The caller gets the
capability-denied error, as the response or as the end of the response stream, once the handler or
producer has stopped. A frame that is already being written is finished first, so expiry does not
close the connection. Policy-bound peers
therefore always allocate request cancellation state. Installed kernels recheck their grants
and expiry before every event delivery and callback. The storage and HTTP brokers recheck expiry
after admission, scope-lock and DNS waits, immediately before the file is opened or the request
is sent. They recheck it again before a write is committed and before read or response data is
returned. An HTTPS request is cancelled when the first grant it needs expires, including the
IP-literal and private-network grants. An IR run admitted before expiry can finish within its wall-time budget. Explicit revoke and replacement signal
cancellation, start peer teardown, terminate the worker and revoke registered kernels. This
removes kernel subscriptions, releases nested services and cancels cooperative producers.
Policy-bound callbacks recheck the declared event and its grants before delivery. Pending pushes
and result requests receive cancellation on revocation. A result returned after cancellation is discarded.
Await peer disposal and worker exit for teardown completion. A completed write or a sent HTTP
request cannot be undone. Host implementations must honor cancellation.

`WorkerSupervisor.GetUsage(pluginId)` samples CPU time, memory and process count. On Linux they
come from the worker's cgroup (`cpu.stat`, `memory.current` including tmpfs and kernel memory, and
`cgroup.procs`), or from the bubblewrap process tree under the per-process opt-out. On Windows the CPU time and process count cover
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
stored usage. A reconciliation uses one operation slot, is bounded by the operation timeout and is
audited as `file.reconcile`. It skips roots whose write grant already expired. It is denied when
none is left or when a grant expires during the call, because its result would be incomplete. Delete retired data according to host retention policy. Binary streaming,
distributed quota coordination and host-managed credential services are separate extensions.

The audit buffer drops its oldest entry at capacity and bounds its diagnostic text fields.
Decisions include an operation, redacted resource, plugin ID, policy version, correlation ID,
timestamp, outcome and observed bytes or duration when available. Bound downstream sinks too.
Broker audit reasons are `granted`, `denied: <fixed reason>`, `failed`, `cancelled` (the
caller's token), `timed out` (the operation deadline), `expired` (the admitted HTTP grant expired
during the request) or `revoked`. `Allowed` is true only for a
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
| Linux x64 and arm64 | Preview. Requires a non-root host (enforced), Linux 5.6 or newer with cgroup v2, user, PID, network and cgroup namespaces, procfs, bubblewrap 0.8 or newer (`--disable-userns`, `--size`, `--bind-fd`), bash, util-linux prlimit, libseccomp.so.2, a delegated cgroup v2 parent and compatible system policy. CI exercises Linux x64. |
| Windows 10 version 1709 and newer | Preview. Uses a Less Privileged AppContainer (LPAC) with no capabilities, temporary ACL grants for the explicit read/write paths, an inherited-handle allowlist, a private desktop, the child-process policy and a Job Object for process-tree membership, process, memory, total CPU and UI limits. The host must run under an account allowed to create AppContainer profiles and modify the granted paths' ACLs. |
| Other platforms | Unsupported. No ordinary process fallback. |

The Linux backend creates new user, PID, network, IPC, mount, cgroup and UTS views, drops
capabilities and disables nested user namespaces. It always isolates the network and rejects
`RequireNetworkIsolation = false`. Its seccomp filter denies child processes while allowing
runtime threads, namespace and mount calls including the new mount API, tracing and cross-process
memory access, kernel keyrings, BPF, io_uring, module, swap, reboot and quota calls, and sockets
other than Unix, IPv4 and IPv6. It supplies a private procfs and devices, library paths, prlimit
and a 16 MiB temporary filesystem. A host-side wrapper joins the worker's cgroup before bubblewrap
runs and closes every inherited descriptor except standard input, output and error. Each read
and write path must be absolute and free of symbolic links. The host opens it without following
links and bubblewrap binds that descriptor, so a later swap cannot redirect the mount. Paths that
equal, enter or contain kernel interfaces, `/etc`, `/run`, `/var/lib`, `/root`, credential
directories in home directories or the runtime directory are rejected, as are `/`, `/home`, a
home directory itself, `/tmp` and `/var/tmp` as a whole. A read path inside a writable path is
rejected. The operator must still review the contents of all mounts, including system library
trees. Never bind management sockets, credentials or shared writable scratch. Use the smallest
runtime distribution practical. Leave startup authentication enabled: it turns every sandbox
setup failure into a launch failure. Without it, failures before the namespaces exist throw,
while later setup failures surface as a nonzero exit.
The challenge binds one launch to a plugin identity and policy version. The worker knows its
own startup secret. The private pipe pair and host session determine authority.

The Windows backend launches the worker as a Less Privileged AppContainer (LPAC) with a fresh
package SID and no capabilities; a .NET 10 console worker that talks over its standard handles
needs none. LPAC tokens are not members of ALL APPLICATION PACKAGES, so the worker cannot use
the files, `HKLM\SOFTWARE` keys and RPC, COM and ALPC endpoints Windows grants to every
AppContainer. It can still read what grants ALL RESTRICTED APPLICATION PACKAGES, such as most of
`System32`. `WindowsAppContainerOptions.UseLessPrivilegedAppContainer = false` selects a standard
AppContainer instead. That is weaker and only for workers that cannot run otherwise.

Deploy the worker and its runtime into a host-owned directory and list it in the read paths. For
a framework-dependent .NET worker copy `dotnet.exe`, `host\fxr` and
`shared\Microsoft.NETCore.App\<version>`, as the sample does, or use a self-contained publish.
The backend never edits ACLs under the Windows directory, Program Files, the lease journal, drive
roots, `ProgramData`, the `Users` directory, any user profile root or the `AppData` roots. A
protected file can be listed only when the worker's token can already read it. Protected
directories and protected paths the token cannot read fail with deployment guidance. Every path
is opened once without following reparse points. The checks use the canonical path of the open
handle, so 8.3 names, substituted drives, junctions and mount points cannot alias around them.
The grant is applied through the same handle. Granted trees must not contain reparse points or
hard-linked files; launch walks each tree (at most `MaxTreeEntries`) and rejects them.

Each grant names only that worker's package SID and is removed on exit. A worker can create files
whose explicit, inheritance-protected DACL names another package or capability SID, for example
ALL APPLICATION PACKAGES. Release therefore walks each writable tree and removes explicit package
and capability entries that were not present when the lease began and are not another live
lease's own grant. Release first terminates the job, so no worker code runs meanwhile. An entry
the host can no longer read or rewrite, for example behind a worker-set OWNER RIGHTS deny, is
reported as a cleanup error. Reparse
points a worker creates in a writable tree are not followed or removed, so the next launch that
grants that tree fails until the host removes them. Read-modify-write of each DACL holds a
session-wide named mutex for the canonical path. Overlapping nested grants from separate leases
can still race inside Windows' inheritance propagation; keep shared dependency directories
read-only and disjoint from writable trees.

Before any grant, the backend appends the profile name, package SID, grants and baseline entries
to a write-through journal in `WindowsAppContainerOptions.StateDirectory` (default
`%LOCALAPPDATA%\DotBoxD\WindowsIsolation`). Profile names encode the owning host process. After a
host crash call `WindowsAppContainerBackend.RemoveOrphanedResources`. It undoes journaled grants
of dead owners, scrubs their writable trees, deletes their profiles and deletes ownerless
`DotBoxD.*` profiles found in the per-user AppContainer mappings. If release or cleanup cannot
finish a step, the journal is kept, `WorkerProcess.DisposeAsync` throws an `AggregateException`
and a later cleanup retries.

Standard input, output and error are the only inherited handles. The pipe ends are created
non-inheritable and marked inheritable only inside a lock around `CreateProcess`. Another
component that calls `CreateProcess` with handle inheritance and no handle list during that
window could still inherit them. The worker starts suspended, detached from any console, on a
private desktop whose DACL grants only the host user, SYSTEM and its package SID. Windows assigns
it to a Job Object at creation. The job bounds active processes and total committed memory,
applies every `JOB_OBJECT_UILIMIT_*` restriction (clipboard, global atoms, USER handles, system
parameters, display settings, desktop switching and `ExitWindows`) and kills remaining
descendants on primary exit or stop. The kernel enforces the user-mode CPU limit. A watchdog
polls the job's user plus kernel time and terminates the job with `STATUS_QUOTA_EXCEEDED` when the
total reaches `MaxCpuTime`, so it can overshoot by up to 100 ms. `RestrictChildProcesses` (default
on) applies `PROCESS_CREATION_CHILD_PROCESS_RESTRICTED`. Disable it only for workers that must
spawn, and bound them with `MaxProcesses`; `MaxProcesses = 1` also prevents children. LPAC tokens
cannot start most images even then. Windows ACL propagation and administrator policy remain
deployment concerns, so inspect the granted paths and run the adversarial isolation suite on
every supported Windows image before enabling hostile multi-tenant use.

The Windows isolation tests run an uncooperative .NET probe from a private runtime copy and
`cmd.exe`. They cover host-secret filtering, cross-worker reads, files and `HKLM\SOFTWARE` keys
granted only to ALL APPLICATION PACKAGES, clipboard and desktop isolation, host named pipes, IPv4
and IPv6 loopback, external addresses and DNS, kernel-heavy CPU use, memory, child processes and
descendants, junctions and 8.3 names, worker-created DACL entries, crash recovery and orphan
cleanup.
CI runs the authenticated sample and the isolation tests in the same job on each operating
system. The Linux tests include two live workers with separate private mounts, process
creation restrictions, lifetime enforcement, crash recovery, usage accounting, cgroup memory
kills for tmpfs and memfd exhaustion, the sandbox-wide task limit, inherited descriptors,
syscall and socket-family denials, the private network namespace, and rejected symlinked,
reserved, overlapping and host-denied mounts. CI delegates a cgroup to the runner and sets
`DOTBOXD_WORKER_CGROUP_PARENT` for the sample and tests.

On Linux, pass a delegated cgroup v2 directory as `LinuxBubblewrapOptions.CgroupParentPath`, for
example through `WorkerIsolationBackendFactory.CreateDefault(LinuxBubblewrapOptions)`. The
directory must offer the memory and pids controllers, hold no processes itself and share a
host-writable ancestor with the host's own cgroup, for example a systemd unit with `Delegate=yes`
whose host process sits in a sibling leaf. Each worker gets a child cgroup with `memory.max` set
to `MaxMemoryBytes`, `memory.swap.max` set to zero, `memory.oom.group` enabled and `pids.max` set
to `MaxProcesses`, which counts bubblewrap's monitor and init too, and every thread: a .NET
worker needs several dozen. `IsolationProfile.MaxCpus` sets `cpu.max` (the parent must then
offer the cpu controller); on Windows the same property becomes a Job Object hard rate cap, and
every Windows worker runs at a fixed below-normal priority class (where the host account may not set a job's
priority class, the job gets every other limit without it). Without `MaxCpus` a worker
that spins every thread competes with the host for every core. The syscall filter denies
inotify, fanotify and POSIX message queues because the kernel charges them to the host user,
not to the worker's cgroup; workers get `DOTNET_USE_POLLING_FILE_WATCHER=1`. Stop and lifetime expiry kill the whole cgroup, which is removed after exit. Launches
fail closed when no parent is configured or it is unusable, unless the host sets
`AllowPerProcessLimitsOnly`. That opt-out leaves tmpfs, shared memory and memfd pages unbounded
and makes the nproc limit count every task of the host user, so never use it for untrusted
plugins. The per-process rlimits for address space, tasks, CPU time, descriptors and core
dumps remain as defense in depth. Set a .NET GC heap limit and leave room for runtime
reservations: the address-space limit equals `MaxMemoryBytes`, and glibc reserves 64 MiB of
address space per malloc arena (eight arenas per core by default), so set `MALLOC_ARENA_MAX`
to a small number or the runtime cannot start on a many-core host. A .NET worker also reserves
about half the address-space limit for its GC heap whatever `DOTNET_GCHeapHardLimit` says and
8 MiB per thread stack; set `DOTNET_GCRegionRange` and `DOTNET_Thread_DefaultStackSize` (both
hexadecimal) so the worker keeps address space to grow into. The cgroup does not bound disk usage of writable mounts. Back them with a
filesystem quota or a size-limited mount. The worker's own `/tmp` is a tmpfs of `IsolationProfile.MaxScratchBytes`
(16 MiB when unset, an empty read-only one when 0) and counts toward its memory limit. On Windows the same
property covers the AppContainer's data folder, the worker's `TEMP`, which Windows creates with full control for the
package SID: 0 rewrites the DACL of every entry in the profile's package folder so AppContainer SIDs get read and
execute only, before the worker starts. A positive cap is refused: a file's creator gets whatever access it asks
for, including DELETE, so a worker could delete a file it holds open with POSIX semantics and keep growing it where
no measurement of the folder sees it, and NTFS quotas (per owner SID) and size-limited volumes (administrator only)
do not fit. Unset leaves that folder writable and unbounded. The supervisor starts a
wall-clock deadline at launch, limits authentication to ten seconds and kills the process tree
on cancellation or stop. A crash ends the session's transport. The host chooses whether to
restart, with a new authenticator and lease. Use `StopAsync` or `StopAllAsync` for shutdown.
Disposal waits at most five seconds for the killed process to exit before releasing its handles.
Drain stderr into a bounded, untrusted diagnostic sink if needed. Avoid logging its contents
verbatim. Unsupported systems, invalid limits, failed namespace setup and rejected proofs
must stop startup.
