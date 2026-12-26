# Changelog

## [Unreleased] - DotBoxD

This release establishes **DotBoxD**, a single contract-first .NET extension runtime spanning
Services, Kernels, and Pushdown.

- **Transport security docs:** a tested mutual-TLS listener and client built from public API, with a warning that
  `PluginConnectionHost` serves whichever peer connects first. See
  [Transport security](https://dotboxd.kamsker.at/security/transport/). The WebSocket walkthrough, whose sample
  transport did not work, is replaced by a tested composition for .NET 10.
- **Merged repositories:** the formerly standalone ShaRPC (RPC framework) and Safe-IR (kernel
  sandbox) projects were combined into one monorepo via history-preserving subtree merges. See
  [Migration from standalone repos](https://dotboxd.kamsker.at/contributing/migration-from-standalone-repos/)
  for how to view pre-merge history.
- **Full rebrand:** all assemblies, namespaces, attributes, and diagnostics renamed to the
  `DotBoxD.*` family (`[RpcService]`, `DBXS###` services diagnostics, `DBXK###` kernel/plugin
  diagnostics). The wire format is unchanged.
- **Central Package Management (CPM):** versions are managed centrally via
  `Directory.Packages.props`; the solution uses the `DotBoxD.slnx` format.
- **New CI / release pipelines:** cross-platform build/test (net8/9/10 on Windows and Ubuntu),
  security & quality gates (rebrand completeness, file-length, spec manifest, API baseline,
  security-boundary tests, docs smoke, GameServer example smoke), CodeQL, benchmarks, and a tag-driven
  release pipeline with provenance attestation.
- **Wire version and compatibility policy:** the frame layout every published package already uses is now
  wire version 1, and CI runs calls between current code and a pinned published release in both
  directions. Two endpoints can opt in to `RpcProtocolNegotiation`, which agrees on the wire version,
  codec, features, frame limit and contract before the first frame. Peers that do not negotiate are
  unaffected. See [Compatibility and support](https://dotboxd.kamsker.at/reference/compatibility/).
- **Contract fingerprints:** a method that returns a plain `Task` no longer makes `RpcContractManifest`
  signatures depend on the .NET version. This changes the fingerprint of every contract with such a method.
  Saved baselines report those methods as changed once, and endpoints that compare fingerprints with each
  other must upgrade together.
- **Release gates:** CI and release packaging now fail on binary breaking changes against a pinned published
  version and on dependencies without an approved license. Tagged releases include an attested CycloneDX SBOM. See
  [release integrity](docs/release-integrity.md).
- **Meta-packages:** `DotBoxD` (net10.0, full stack) and `DotBoxD.Services.All` (netstandard2.1,
  Unity/IL2CPP service bundle).
- **Serializer-owned Services DTO materialization:** the Services source generator no longer rejects
  getter-only properties, private setters, or DTO constructor layouts before the configured
  `ISerializer` can handle them. RPC-specific payload restrictions and explicit-union validation remain
  enforced by the generator.
- **Explained denials:** `PluginServer.ExplainInstallAsync`, `PluginInspection` and
  `CapabilityAuthorizer.Explain` report why a plugin or call is denied, which lowered operations a kernel
  runs and which backend it starts on. `tools/DotBoxD.Cli` does the same for an exported package. See
  [Explain a denied plugin](https://dotboxd.kamsker.at/reference/explain-denials/).
- **GameServer example:** `samples/GameServer/Examples.GameServer.Server` is the maintained
  runnable example for service IPC, event kernels, live settings, host bindings, policies, and
  kernel RPC. Removed sample coverage is tracked in
  [the examples coverage-gaps page](https://dotboxd.kamsker.at/examples/coverage-gaps/).
- **Signed plugin artifacts and capability changes on upgrade:** `PluginArtifactSigning` wraps an exported plugin
  package with its publisher and an RSA-PSS signature, and `PluginTrustPolicy` accepts only publishers and keys the
  host approved. Unsigned artifacts need an explicit opt-in. `PluginCapabilityChanges.Compare` lists the capabilities,
  effects, events and hook results an upgrade adds or drops. All of it is optional: existing package JSON and installs
  are unchanged.
  See [Signed plugins and upgrades](https://dotboxd.kamsker.at/security/signed-plugins/).
- **Statement bodies in event pipelines:** the `Select` of a hook or subscription chain accepts a lambda with a body:
  locals, `if`, loops and awaited host calls, for example `async (e, ctx) => { foreach (...) ... return ...; }`. It
  runs on the host as verified IR, so an event can carry the data its handler needs. Every pipeline and stage type
  gained a `Select` overload that takes `Func<T, TContext, ValueTask<TNext>>`, and `LoweredPipelineComposer` accepts
  steps with `Prefix` statements, so the same step can be written by hand. **Behaviour change:** on in-process
  pipelines a two-parameter lambda that returns `ValueTask<T>` is now awaited, and the next stage receives `T` instead of
  the task.
- **MessagePack constructor checks follow the real formatter:** before sending a DTO with get-only properties,
  `MessagePackRpcSerializer` checks that rebuilding it would not change those values. The check now uses the
  constructor MessagePack itself would call, including `[SerializationConstructor]`, integer and string keys and
  `[IgnoreMember]`, instead of the longest constructor whose parameter names match. Where MessagePack's own
  formatters disagree about a type, the check round-trips the value through the formatter in use. **Behaviour change:** types
  handled by a custom formatter or a built-in one, such as `Version`, are no longer checked, because that formatter
  decides how to rebuild the value. DTOs whose keys feed the wrong constructor parameters now fail instead of being
  sent with changed values. DTOs whose property names differ only by case can now be sent when they arrive intact.
  Frequently sent DTOs whose members are all constructor arguments, including
  arrays and lists of simple values, also skip the serialize-and-compare round trip.
- **`[Capability]` on nested event members is enforced:** the host now finds gated members of the records, lists and
  maps an event carries by checking the verified IR, and rejects a kernel that can read one without declaring it
  (`DBXK044`). Reading one member needs only the capabilities on its path; using a record, list or map as a value needs
  every capability inside it. If a custom event adapter changes a record's shape, any use of that parameter needs
  every capability inside it. **Behaviour change:** regenerate packages whose events carry nested gated members.
  Regenerated packages can declare more than before, also for list and map items read by key and `[KernelMethod]` arguments,
  so the install policy may need more grants. An override of a gated property now keeps the gate, and so does an
  event interface that inherits a gated property. Ids on event members must start with `event.read.` unless a host
  binding that the kernel calls requires the same id; rename others before you regenerate. The event
  index now numbers record fields like the marshaller, so inherited members resolve to the right path (issue #261).
- **Stricter LINQ check in plugin kernels:** `DBXK001` now also rejects `MinBy`, `Distinct`, `Take(Range)`, `ThenBy` and
  `ThenByDescending`, which can scan or buffer a whole retained collection. `Take(int)` is still allowed. A LINQ operator
  that the analyzer does not know, such as one from a newer runtime, is rejected as well.
- **Server-extension DTO parameters & broader type support:** `[ServerExtensionMethod]` entrypoints now
  accept record/value-object parameters - including nested DTOs and plain `class` DTOs - on the grafted
  client path, matching the typed-proxy path (issue #41). The proxy and grafted clients now share one
  marshaller, which also fixes invalid generated C# for a record return whose field is a `List<T>`.
  Additionally: **enums** marshal through their underlying integer (params, returns, and DTO fields); DTOs
  with `init`/`set` properties and no matching constructor are reconstructed via an object initializer
  (parity with the runtime marshaller); and a DTO that **inherits public properties** from a base type is
  now rejected with a clear diagnostic instead of silently dropping the inherited fields.
  `samples/GameServer` adds a `WorldRangeQuery` value-object example
  (`RangeMonsterKillerKernel.KillMonstersInRangeAsync`).
- **Server-extension `Dictionary<K,V>` / map support:** `[ServerExtensionMethod]` entrypoints now accept
  `Dictionary<K,V>` / `IReadOnlyDictionary<K,V>` / `IDictionary<K,V>` as parameters, returns, and nested DTO
  fields (issue #44). This adds a wire `Map` kind to `KernelRpcValue` (entries are a flat key/value
  sequence; additive public-API change) with codec, converter, and runtime-marshaller support, and the
  generated client marshals dictionaries to/from it. A kernel body can also read a map (`dict[key]`,
  `dict.ContainsKey(key)`) and build one (`new Dictionary<K,V>()`, `dict[key] = value`), lowered to the
  `map.get`/`map.containsKey`/`map.empty`/`map.set` kernel intrinsics. Map keys must be scalar
  (`bool`/`int`/`long`/`string`/enum); a non-scalar key is rejected at generation time. Not yet supported
  (no runtime intrinsic): `dict.Count`, iterating a map, and `dict.Add`/`dict.Remove`.
- **Allocation-free generated-client response validation:** generated server-extension proxies and grafted
  clients now validate response bytes with the editor-hidden public `KernelRpcPayloadReader.SkipValue()`
  primitive and project typed results directly from the payload, avoiding a temporary `KernelRpcValue` tree.
  New analyzers detect older runtimes that lack this primitive and retain the legacy generated path. Unit
  responses keep their existing exception behavior; a known-but-wrong wire kind for a payload-bearing return
  now fails with `FormatException` from the payload reader instead of `NotSupportedException` from the former
  value-tree projection.
- **Lean, collision-safe server-extension request helpers:** generated clients now emit conversion helpers only
  for framework types that actually match a request or legacy response shape. Helper names also avoid the
  generated service/extension method, so valid methods such as `WriteKernelRpcValue0` or
  `DateTimeToWireOffset` no longer produce raw C# name-collision errors.
- **Lean branched interpreter plans:** interpreted branched I32/F64 loops now store empty and single-assignment
  branches without short-lived plan arrays while retaining ordered arrays for multi-assignment branches.
  Branch-dependent fuel, cancellation/deadline checks, debug fallback, and sandbox resource accounting remain
  unchanged.
- **Lean parameter-only interpreter frames:** raw I32/I64/F64 frames whose slots are all initialized parameters
  now reuse an empty assignment-state sentinel instead of allocating a redundant `bool[]` per invocation. Frames
  with distinct locals retain per-slot tracking and read-before-assignment behavior.
- **Lean mixed interpreter frames:** mixed frames now allocate raw assignment state only when a raw local exists
  after the leading parameter region. Boxed locals continue to track assignment through their null/non-null slot,
  so a frame with raw parameters and boxed locals can reuse the empty sentinel while genuine raw locals retain
  read-before-assignment validation.
- **Array-free scalar interpreted local calls:** synchronous one-, two-, and three-argument calls to module-local
  functions now carry evaluated values directly into the callee frame. Pending operands, host bindings, collection
  constructors, and calls with four or more arguments retain their existing array-backed paths and ordering.
- **Allocation-free straight I64/F64 assignments:** interpreted non-debug assignments over I64/F64 literals and assigned
  raw locals now evaluate checked arithmetic directly into primitive target slots. Direct `numeric.toI64`/`numeric.toF64`
  assignments use the same primitive handoff; unsupported calls, pending operands, and debug tracing retain the generic
  evaluator.
- **Allocation-free I64/F64 return intermediates:** eligible non-debug unary and arithmetic return trees now remain
  primitive until the one `SandboxValue` required by the public result. Prepared literal identity, plain-variable returns,
  calls and pending continuations, trace order, checked/finite math, and resource accounting retain their existing paths.
- **Allocation-free MessagePack envelope read state:** request and response formatters now keep their synchronous,
  formatter-private field-tracking state on the stack. Field ordering, duplicate and required-field validation, unknown
  field depth limits, stream decoding, and trailing-byte rejection are unchanged.
- **Lazy interpreter audit envelopes:** strictly eligible in-process interpreter runs that suppress successful summaries,
  disable debug tracing, and declare no binding references now defer their normal run identity and in-memory audit sink
  until audit evidence is actually needed. Failures and unexpected audited access materialize the full envelope, preserving
  event ordering, identity, and resource accounting instead of discarding evidence through a shared no-op sink.
- **Names that look like credentials in audit records:** a file path such as `basic plan.txt`, an HTTP path such as
  `/basic%20plan`, an HTTP host such as `token:8443`, or the policy id `basic` no longer turns an interpreted or worker
  run into `HostFailure` after its work was done. Each reads like a credential, and the host refused the record. File
  and HTTP paths are now fully redacted when recorded, for compiled runs too, so the file is recorded
  as `basic [redacted]`. Policy ids containing `accountkey:` or `privatekey:` are now recorded as `[redacted]`.
- **Race-safe required binding audits:** default in-memory audits now give every required-audit call a unique flow identity,
  including sync-declared bindings that return pending work and calls that fail during preflight. Terminal evidence is
  claimed by its originating invocation, fallback arbitration shares the destination event gate, and matching late writes
  are suppressed without shortening the wall-time budget. Custom sinks retain their documented checkpoint contract.
- **Value-type compiled attempt handoff:** public compiled host executions now carry the private result-or-fallback attempt
  between host helpers in a readonly value envelope, removing one 32-byte object from each successful dispatch. Audited
  successes, compiled failures, verifier fallback, and the public and generated-code ABI remain unchanged.
- **Allocation-free warmed compiled cache hits:** the non-persistent reflection compiler path now creates compilation and
  materialization factories only on cache misses, while preserving atomic same-key coalescing and LRU updates. Inline-await
  closure state is likewise created only when that pump is selected; cancellation, custom/persistent compilers, audit, and
  fallback behavior are unchanged.
- **Cached direct compiled record types:** generated input and return validation now uses bounded generated-code ABI sugar
  for direct one- and two-field records of built-in scalars, removing the immutable descriptor graph while retaining the
  metered field array. The existing public `TypeRecord` primitive, nested/opaque/noncanonical records, and records with
  three or more fields keep their legacy paths; compiler and verifier identities advance to version 11.
- **Reusable Auto compiled no-audit state:** serialized installed kernels now reuse their resource meter and sandbox context
  after Auto mode has completed a successful binding-free compiled run. Auto still interprets its mandatory first run,
  re-evaluates selector and hotness decisions, returns full execution results, and uses the host provider caches; failures,
  fallback, cancellation-token changes, revocation, audited runs, and binding entrypoints retain their prior paths.
- **Value-type interpreter loop comparisons:** eligible I32 `while` and branched-loop plans now embed their immutable
  comparison plan instead of allocating a separate object per execution. F64 branched planning removes both the rejected
  tentative I32 comparison and the selected F64 comparison allocation; evaluation order, fuel, loop accounting, and
  unsupported/debug fallback behavior are unchanged.
- **Allocation-free I64 plan slot predicates:** eligible I64 loop planners now carry frame assignment state and
  source-ordered earlier targets in a readonly value instead of allocating captured slot-read predicates. Single- and
  multi-assignment planning retain checked arithmetic, read-before-assignment validation, fuel, and whole-body fallback.
- **Allocation-free live-state snapshots:** installed kernels now publish an immutable copy-on-write synchronizer snapshot
  when class-shaped live state is registered instead of cloning the registry on every input build or flush. Registrations
  made during a synchronization become visible on the next pass, callbacks remain outside the registration lock, and
  `AsyncSet` deferred-action lists remain caller-owned.
- **Generated plugin facade exposes its connection:** `[GeneratePluginServer]` facades now expose
  `ControlPlane` (the typed control-service proxy) and `Connection` (the `RpcPeerSession` opened by
  `StartAsync`), so a plugin can call its own control-service methods or further `[RpcService]` contracts
  the host provides on the same connection. `ControlPlane` and `Connection` are now reserved world member
  names. `HoldUntilShutdownAsync` re-issues the hold when the connection's request timeout expires while the
  connection is still up, so it lasts until the host releases it or the connection drops.
- **Record projections on same-compilation generated registries:** a remote `Select(e => new Record(...))`
  on a registry generated in the same compilation (for example `server.Subscriptions` of a local
  `[GeneratePluginServer]`) now lowers. The registry type does not exist yet while the generator runs, so the
  constructor is chosen by shape (accessible, non-copy, matching arity and argument names) and field types are
  still checked against the lowered values; a mismatch fails closed with `DBXK111`.
- **Disposable sub-service handles work with host bindings:** an `[RpcService]` handle interface may extend
  `IAsyncDisposable`/`IDisposable` so RPC callers can release the host-side instance; `AddBindingsFrom` now
  skips those lifetime members instead of rejecting the contract. The instance-registry limit error explains
  how to release handles.
- **Bounded subscription delivery:** each plugin-owned subscription handler and event-index entry now has at
  most 64 deliveries in flight. Further events are dropped for that handler only and reported to
  `onSubscriptionFault` as the new `SubscriptionOverflowException`, so a plugin that stops answering
  `RunLocal` pushes, or is slower than the publish rate, cannot grow the host's pending work without bound.
  Host handlers (`InvokeHostHandler`) are unchanged.
- **Per-kernel execution cost:** `InstalledKernel.Usage` (`KernelExecutionUsage`: executions, failures,
  cumulative execution time) lets a host attribute sandbox cost to the plugin that installed a kernel and stop
  one that uses more than its share.
- **Generated plugin builders connect over any transport:** `[GeneratePluginServer]` builders gain
  `FromTransport(ITransport)` next to `FromPipeName`, so a plugin can reach its host over, for example, the
  authenticated standard streams of a DotBoxD.Isolation worker (`WorkerRpcChannel` in a `SingleConnectionTransport`).
- **Hosts can choose which plugins answer a result hook:** `ResultHookDispatchOptions.KernelFilter` admits
  installed kernels per dispatch (for example by `InstalledKernel.OwnerId`), so a host whose event concerns an item
  one plugin owns can ignore every other plugin's hooks, whatever their priority. Host-registered handlers
  are not affected.
- **Deep call chains are rejected before analysis:** module validation now measures the static call chain without
  recursion and rejects chains deeper than 256 functions with `E-CALL-DEPTH`. Before, an untrusted package that
  chained thousands of tiny functions (well inside the import size limits) overflowed the host's stack while it
  was being validated, which killed the host process.
- **Push deadline for remote `RunLocal`:** `WireOptions.LocalPushTimeout` (default 30 s, `Timeout.InfiniteTimeSpan`
  to disable) cancels a push the plugin does not accept in time and reports it as a `TimeoutException`, so a
  plugin that stops answering cannot hold a publisher or a delivery slot forever.
- **Plugin connections cancel abandoned handlers:** the default `PluginConnectionHost` profile now enables
  inbound request cancellation, so a call the plugin abandons or disconnects from frees its dispatch slot and the
  connection can drain and dispose the plugin's session.
- **`PluginSession` ownership checks do not wait for installs:** `Owns` and `TryGetOwned` read a published
  snapshot instead of taking the install lock, so calls that check ownership no longer block thread-pool threads
  while another install validates and prepares a package.
- **Installed kernels own their compiled code:** the host's compiled-code caches are shared LRUs of 64 entries,
  so with more hot entrypoints across all plugins every run of a binding-calling kernel recompiled, outside its
  wall-time budget and charged to whichever kernel missed. An installed kernel now pins its compiled executables
  for its lifetime (released on uninstall/revocation), Compiled- and Auto-mode installs compile every runnable
  entrypoint during install instead of on the first event, and a compile or verification failure is remembered
  per pinned entrypoint instead of retried every run. The host's `ExecutionMode` always applies; the manifest's
  `mode` is informational.
- **Server-extension arguments are decoded under the kernel's limits:** `InstalledKernel.InvokeServerExtensionRpcAsync`
  decodes through the new `KernelRpcBinaryCodec.DecodeArguments(payload, ResourceLimits)`, which rejects a payload
  larger than the kernel's limits could encode and enforces string length, total string bytes, list length, map
  entries, collection depth, and total elements before allocating each value.
- **Object-declared MessagePack payloads are rejected from the header:** `object`-typed RPC payloads that are
  arrays, maps, binary, or extensions fail before they are decoded instead of after materializing the container.
- **Bounded decoded size per request:** `RpcPeerOptions.MaxInboundDecodedElements` rejects a request whose arguments
  declare more collection elements than allowed before any argument is decoded (serializers opt in through the new
  `IPayloadElementBudget`, implemented by `MessagePackRpcSerializer`). One-byte elements previously let an 8 MB
  frame decode into millions of host objects. The `PluginConnectionHost` profile uses 64K elements.
- **The decoded-element budget covers responses and stream items:** with `MaxInboundDecodedElements` set, a response
  to an outbound call that declares too many elements fails that call with `ServiceProtocolException` (counted toward
  `MaxProtocolErrorsPerSecond`), and an over-budget `IAsyncEnumerable` item faults its stream, asks the sender to
  stop, and is reported as a protocol error, in both cases before anything is decoded. A plugin can no longer bypass
  the budget by expanding a reply to a call the host makes into it, or a stream item, instead of a request.
- **A decoded-element budget can no longer be silently unenforced:** `RpcPeer.Over` throws `ArgumentException` when
  `MaxInboundDecodedElements` is set but the serializer does not implement `IPayloadElementBudget`, and so does
  `RpcHost.Listen` for its shared options (a misconfigured host fails at startup instead of failing every accepted
  connection; options from the per-connection factory are still checked per connection). Before, the limit was
  skipped without notice. `PluginConnectionHost` now documents that non-null options replace its plugin
  profile rather than adding to it, so a host passing its own options should derive them from
  `PluginPeerOptions.CreateDefault()` to keep the untrusted-peer limits.
- **An authenticated worker channel lends its session to authorization:** over an `IAuthenticatedRpcChannel`, peer
  options that configure a capability policy, resolver or authorizer without `InboundCapabilitySession` now
  authorize against the session the channel was authenticated for, instead of denying every call. With no
  authorization configured, every provided service stays callable; `IAuthenticatedRpcChannel` and
  `InboundCapabilitySession` now say so explicitly.
- **Worker capability brokers bound their peer:** `WorkerCapabilities.CreatePeerOptions` adds a decoded-element
  budget, a protocol-error disconnect and a bounded drain wait to its existing byte, queue and concurrency limits.
- **Per-session install limits:** `PluginSessionOptions` caps how many kernels one `PluginSession` owns at once
  (`MaxOwnedKernels`, refused with `DBXK068`) and how many installs it may attempt over its lifetime
  (`MaxInstallAttempts`, refused with `DBXK069`; failed, cancelled and replacement installs count). A refused install
  is rejected before the package is validated or compiled. Replacing an id the session already owns does not take a
  new slot, and uninstalling (or the host removing a kernel) frees one. Set the limits per session with
  `PluginServer.CreateSession(PluginSessionOptions)`, or for every session created without options (including the
  ones `PluginConnectionHost` mints per connection) with the new `sessionOptions` argument of `PluginServer.Create`.
  Both limits are off by default. Before, a host that exposed install over RPC let a plugin install kernels under
  as many ids as it liked. The session's bookkeeping after each install also no longer copies the whole server
  registry; it checks only that session's own install ids.
- **Per-plugin kernel id namespaces:** `PluginSessionOptions.KernelIdNamespace` gives a session its own kernel id
  namespace, chosen by the host. A plugin id names one kernel per namespace, so sessions in different namespaces
  install the same ids without meeting, and a plugin that installs first can no longer take (and block) the ids of a
  plugin that has not installed yet. A session's own lookups (`TryGetOwned`, `UpdateSettingsAsync`, `Uninstall`)
  resolve ids within its namespace; host code reaches a namespaced kernel with the new
  `KernelRegistry.Get(namespace, id)` / `TryGet(namespace, id, out kernel)` and reads `InstalledKernel.KernelIdNamespace`.
  `KernelRegistry.Get(id)` / `TryGet(id)` still resolve the shared (`null`) namespace first and otherwise only an id
  that a single namespace holds. Within one namespace an id another session holds is still refused (`DBXK060`).
  `PluginConnectionHost.StartAsync` gains overloads that take the `PluginSessionOptions` for the connection's session.
  Off by default: without a namespace every session shares one, as before.
- **Remote error text is bounded:** the message and type of an error a remote peer reports (a failed call, a failed
  stream) are cut to 256 characters before they become a `RemoteServiceException`, the same cut this peer applies
  to the errors it sends. A peer can no longer push megabytes of text into the host's exceptions, logs and traces.
- **BREAKING - TCP server binds to loopback by default:** `new TcpServerTransport(port)` now listens on
  `IPAddress.Loopback` (`127.0.0.1`) instead of `IPAddress.Any`. The TCP transport has no authentication and no
  encryption, so the old default gave anyone who could reach the port cleartext access to every provided service.
  Servers that must accept remote connections now opt in explicitly with `new TcpServerTransport(IPAddress.Any, port)`
  (or a specific interface address), and must then authenticate peers and run over a trusted network or a TLS
  tunnel. The `(IPAddress, int)` and `(string, int)` overloads are unchanged.
- **Protocol-violation floods disconnect:** `RpcPeerOptions.MaxProtocolErrorsPerSecond` counts malformed or rejected
  frames, cancels for unknown requests, unsolicited responses, and frames for unknown streams; past the limit the
  read loop fails and the peer disconnects (raising `Disconnected`). Off by default; 256/s in the plugin profile.
- **Bounded drain on disconnect:** `RpcPeerOptions.InboundDrainTimeout` bounds how long teardown waits for inbound
  handlers that ignore cancellation before raising `Disconnected` and abandoning them. It stays infinite by default
  for compatibility; the `PluginConnectionHost` profile uses 5 s, so a stuck host handler no longer keeps a gone
  plugin's session and kernels alive or hangs host shutdown.
- **Inbound stream declarations must match the method:** a request that declares stream handles its target method
  does not take - any streams for a non-streaming service, an unknown method, or the wrong number or kind of
  streams - is now answered with a protocol error (counted toward `MaxProtocolErrorsPerSecond`) before any stream
  receiver is registered or credit granted. A request with streams for a service that does not resolve (unknown, or
  inbound calls rejected) gets the usual not-found or rejection error without its streams ever being registered,
  and is not counted as a violation: its streams are tombstoned and their senders sent StreamCancel before the
  error, so an empty or failing stream argument's terminal frame is consumed silently (stream data sent there was
  never credited and still counts). Before, every declared stream was registered and credited at accept time, so a
  plugin could park streams on any call. Generated
  dispatchers for streaming services implement the new `IInboundStreamMetadataDispatcher`; a hand-written
  dispatcher can implement it for the same check (without it, streams are still checked when claimed). Requests with
  streams for a non-streaming service now fail before the handler runs instead of after it.
- **Worker CPU is capped by the OS:** new `IsolationProfile.MaxCpus` bounds how many CPUs an isolated worker may
  use at once, whatever it does with its threads: a cgroup `cpu.max` quota on Linux (the delegated parent then needs
  the cpu controller; a profile with `MaxCpus` and no cgroup fails to launch) and a Job Object hard rate cap on
  Windows. `LinuxBubblewrapOptions.MaxCpus` remains as the default for profiles that do not set it. The Windows rate is a share of
  all the machine's processors. **Behavior change:** every Windows worker's Job Object now also fixes its priority
  class at below normal (skipped where the account may not set it). That is a courtesy, not a bound, since a thread
  can still raise its own priority inside the class; `MaxCpus` is the bound.
- **A worker's own storage can be capped:** new `IsolationProfile.MaxScratchBytes` bounds what an isolated worker
  can store besides its granted write paths. On Linux it sizes the worker's `/tmp` tmpfs (rounded down to whole
  pages, still charged to the memory cgroup); 0 gives an empty read-only `/tmp`, and leaving it unset keeps 16 MiB.
  On Windows it covers the AppContainer's data folder (the worker's `TEMP`, `LOCALAPPDATA` and `APPDATA`), which
  Windows gives the worker full control of and which nothing bounded before: 0 makes the folder read-only to the
  worker before it starts, and a positive cap is refused (`IsSupported` is false and the launch throws
  `WorkerIsolationUnavailableException`), because a host without administrator rights has no way to bound a folder
  that a hostile worker cannot evade. A cap that cannot be applied fails the launch; unset keeps today's behavior.
- **Linux workers cannot use up the host account's per-user kernel quotas:** the syscall filter now denies
  `inotify_init`/`inotify_init1`, `fanotify_init` and `mq_open`. These objects are charged to the host user, not to
  the worker's cgroup, so a worker holding a few hundred file watchers left the host user none. **Behavior
  change:** a sandboxed worker can no longer use `FileSystemWatcher`; the launcher sets
  `DOTNET_USE_POLLING_FILE_WATCHER=1` (overridable in the launch request) so .NET configuration reload polls.
  Workers also start with no realtime priority (a realtime thread is not held back by the CPU quota), no POSIX
  message-queue bytes and at most 1024 pending signals, instead of inheriting the host's limits.
- **A worker's exit code could be read as 0:** `System.Diagnostics.Process` records "has exited" one statement
  before it records the exit code, and `WorkerProcess` let several threads ask at once (a caller's wait, the
  supervisor's own wait, a kill checking `HasExited`). One of them could then read exit code 0 for a worker that
  failed or was killed, and concurrent waits could hang. `WorkerProcess` now reads the process's state under one
  lock and its exit code exactly once.
- **A canceled outbound stream's pump could hang forever:** when the remote side canceled a stream and the call then
  ended, the stream's state was canceled and its credit semaphore disposed back to back. A pump still on its way out
  of the credit wait was dropped from the semaphore's waiter list and then waited for a release that could no longer
  come, so it never sent the terminal frame its receiver was waiting for and was leaked, one task and one stream
  tombstone per occurrence. It needed a slow or busy machine to show. The semaphore is no longer disposed, and the stream's
  cancellation source is disposed only once no cancel is still running its callbacks (a source disposed during a
  cancel drops the callbacks it had not started, which lost the same wake-up another way).
- **Bounded outbound backlog:** new `RpcPeerOptions.MaxPendingOutboundFrames` limits the frames a peer may have
  waiting to be written. A remote side that stops reading blocks the write in progress and everything behind it, and
  frames the peer owes by protocol (stream credit, cancels, responses) are sent whether or not anyone awaits them, so
  the remote side could grow that backlog without bound. Past the limit the send fails and the connection is closed
  like a remote close (raising `Disconnected`). `null` (the default) keeps the earlier unbounded behavior;
  `PluginPeerOptions.CreateDefault()` sets 8192 and now also limits response streams to 16 per connection, and
  `WorkerCapabilities.CreatePeerOptions()` sets 256 and the narrowest stream limits. The disconnect does not depend on
  the blocked read returning: the peer runs its teardown itself after closing the channel.
- **A read loop parked on the inbound byte budget leaves it on teardown:** with `MaxInboundBytes` reached, the read
  loop waits for handlers to release bytes before it queues the next request. A teardown that does not cancel the read
  loop (dropping a remote that stopped reading) did not end that wait, so the loop and the frame it held stayed parked
  until the handlers finished, which for a handler that ignores cancellation was never. Stopping the inbound queue now
  closes the byte budget, ending the wait the way completing the queue already ended a wait for a queue slot.
- **Behavior change - the request timeout covers the request write:** `RpcPeerOptions.RequestTimeout` used to start
  once the request was written, so a call whose write was blocked (queued behind other sends, or to a remote that
  stopped reading) waited forever. The timeout now covers the whole call, write and response, and the response wait
  gets only what is left. A write the timeout outlasts is not interrupted (a frame cut off midway would corrupt the
  connection); the call fails with `ServiceTimeoutException` and a cancel frame is queued behind the write in case it
  still goes out. Calls with `Timeout.InfiniteTimeSpan` (the plugin profile's default) are unchanged.
- **Behavior change - cancelling one call no longer closes a shared connection:** on stream, named-pipe and TCP
  connections a send's cancellation token now covers only the wait for its turn to write. A frame whose write started is
  written in full; before, cancelling it cut the frame off and closed the connection, which failed every other call on
  it. A cancelled call still ends at once with the caller's `OperationCanceledException`, and a cancel frame follows if
  its request was written after all. Code that calls `SendAsync` on such a connection directly and cancels a started
  write now waits until the write ends or the connection closes, so to give up on a remote that stopped reading, close
  the connection. A peer whose remote closed its sending side closes the connection if a write is still in progress.
  A started write that closing a `StreamConnection` ends fails with `ObjectDisposedException`.
- **Credit and cancel frames for unknown streams count as protocol errors:** these frames name the receiving side's
  outbound streams, and ones naming no stream were accepted silently, so a remote could send them without limit. A
  well-behaved remote can still send a few for a stream that just ended (credit it returned before it saw the end, at
  most one frame per slot of the 4-chunk credit window, and one cancel), so each outbound stream that ends forgives 5
  such frames, banked up to 5120; past that allowance each one is reported as an "Unknown stream id" protocol error
  and counts toward `MaxProtocolErrorsPerSecond`. A flood is thus bounded by the streams the remote really ran.
- **BREAKING - request names are length-limited on the wire:** the MessagePack codec refuses a request whose
  service name, method name or instance id is longer than 1024 UTF-8 bytes, before decoding it. These routing keys
  were decoded ahead of every dispatch limit and held while the request was queued, so a peer could spend a whole
  frame on one of them.
- **Validation cost follows module size:** a type inferred from nested collection calls is now depth-checked like a
  declared one (`E-TYPE-UNKNOWN`), validation messages show types cut to 160 characters (new
  `SandboxType.ToDisplayString`), and `SandboxValidationException.Message` spells out at most 32 diagnostics (all
  remain in `Diagnostics`). Before, a 30 KB module could make the validator allocate gigabytes of message text. The
  validator and compiler also check the remaining stack while they recurse and fail the module (`E-IR-DEPTH`)
  instead of overflowing it: the call-depth and expression-depth limits multiply, which could end the process on a
  thread with a small stack. Module, function, parameter, local and call names are limited to 256 characters
  (`E-IR-ID`): they are copied into every path, message and key built from them, so one 64 KB name made the work
  after validation grow with name length times module size.
- **Compiled and interpreted kernels agree in more cases:** a module function that reuses the id of a host binding
  (for example `math.sqrt`) is now called everywhere, as validation already specified. Before, compiled fast paths
  failed with a `ValidationError`, a local `time.nowUnixMillis` failed when interpreted, and a local `string.equals`
  could make the event index skip events. A `forRange` over F64 values no longer marks its target as non-negative when
  the range may be empty, so a later `math.sqrt` of a negative value charges the same host calls in both modes. An F64
  loop with a short expression that ends the body of another loop now passes verification instead of losing the
  compiled tier.
- **Stricter verifier for uncharged literals:** the verifier follows an uncharged literal across branches and rejects
  generated code that copies or returns it before it is charged. Compiler and verifier identities advance to
  versions 18 and 16.
- **Preparing a kernel has a size limit and can be cancelled:** a module that nests deeper than 512 levels
  (`E-IR-DEPTH`), or has more than 100,000 nodes, more than 1,048,576 characters of names and text, or a type of more
  than 1,024 nodes (`E-IR-LIMIT`), is refused before anything recursive walks it. A node counts each time it is
  reached. Before, a deep module built in memory overflowed the host's stack, and one whose nodes shared their
  children could keep validation busy forever. Of these limits only the ones on types and reached bindings can refuse
  a module that JSON import accepts. The type limit also covers types that analysis derives and the return types of
  bindings a module calls. Type names of more than 64 characters, which were never valid, and modules whose functions
  reach more than 1,000,000 bindings in total (a binding counts for each function that reaches it) are refused the
  same way. `SandboxHost.PrepareAsync` and plugin installs now observe their cancellation token during validation and
  hashing.
- **`SandboxHostWorkerClient` prepares a plan once for all requests that wait for it:** a request whose token expires
  no longer waits for its preparation to end but throws `OperationCanceledException`, which hosts report as before, and
  the preparation is kept for later requests. At most 32 plans are prepared at once; a request for one more waits.
- **A plugin package with more than one hook subscription is refused after checking the first:** each wrong one used to
  add a message that repeats the module's kernel name, so a package of 200 KB could take over 1 GB.
- **Hashing a module no longer builds its canonical form in memory:** each backslash or control character in a string
  doubles per level of nested expressions in that form, so a JSON module of under 1 KB could take gigabytes. It is now
  hashed as it is written, with the same result, and refused past 1,073,741,824 characters (`E-IR-LIMIT`).
  The entries of all map literals in a module, which only a module built in memory can have, are limited to
  16,777,216 characters together.
- **Compiled kernels are compiled to native code at install:** every emitted method is prepared when the artifact is
  loaded, so the first run of a kernel no longer pays for JIT compilation inside its caller (for a result hook, the
  host's own loop) before the first deadline check.
- **`log.*` refuses an over-long message before sanitizing it:** the length limit used to be applied after the
  whole message had been scanned for secrets, which let a kernel buy an uninterruptible scan of up to 64 K
  characters for two fuel.
- **Result hook faults name their kernel:** `ResultHookFault.Kernel` is the installed kernel whose filter or handler
  faulted, so a host can attribute the fault to the plugin that installed it.
- **Bounded inbound stream memory:** new `RpcPeerOptions.MaxInboundStreamBufferedBytes` bounds the stream data a
  peer buffers or has granted credit for. Each credit reserves a maximum-size frame until its chunk arrives; read-ahead
  credit is granted only within the bound (backpressure, no dropped data), while a reader waiting on an empty stream
  is still granted one frame, so streams whose sender sits on its credit, or whose data is not read yet, slow others
  to one chunk at a time but cannot stall them. Hard ceiling: bound + `MaxInboundStreamsPerPeer` × 16 MiB (320 MiB
  for the plugin profile). With a bound set, a request's streams get no credit until its handler claims them, data
  sent without credit aborts the stream and counts as a protocol error, and when a request ends everything its
  streams hold is returned to the bound, even a chunk a handler that read a `Stream` or `Pipe` argument only partly
  (and never disposed it, as generated dispatchers do not) left behind; such pipes' pumps are woken and fail the pipe
  (a reader never sees truncated data as a clean end), and a `Stream` handed to work that outlives the call fails
  its next read instead of being disposed under it. Streams released by a request never pile up in the budget's
  credit queues. `null` (the default) keeps the earlier per-stream window, which let a plugin pin up to
  1024 streams × 4 × 16 MiB ≈ 64 GiB of host memory behind slow or queued calls.
- **Handlers may return before reading a stream argument to the end:** when such a call ends, each stream still
  open is tombstoned and its sender sent StreamCancel before the response, so data the caller already had credit
  for and its terminal frame are consumed silently. Before, they arrived as "Unknown stream id" protocol errors,
  which with `MaxProtocolErrorsPerSecond` could disconnect a well-behaved caller. Tombstones a sender may never
  clear give way to newer ones and to a stream reusing the id, so they cannot exhaust the tombstone set.
- **Public plugin peer profile:** `PluginPeerOptions.CreateDefault()` returns the bounded profile
  `PluginConnectionHost` uses, now with at most 4 inbound streams per request, 16 per connection and 64 MiB of
  inbound stream memory. The new copy constructor `new RpcPeerOptions(source) { … }` lets a host change one limit
  without restating the rest, and `RpcMessagePackIpc.Listen(…, PluginPeerOptions.CreateDefault())` is the
  hand-written equivalent of the host's listener (`Listen`'s own default profile is for trusted clients).
- **Per-frame read deadline:** besides the idle timeout, each frame read phase (length prefix, body) must finish
  within four idle timeouts, so a peer that trickles one byte per idle period can no longer hold a frame buffer of
  up to 16 MiB forever. The idle policy between frames is unchanged.
- **Live-setting limits:** string live settings longer than the kernel policy's `MaxStringLength` are rejected at
  install and update time (`DBXK023`), and a manifest may declare at most 64 live settings (new `DBXK025`). Failed
  fire-and-forget live updates are no longer retained until the next flush.
- **Cheaper UI commits and instance release:** a UI binding kernel that calls only pure bindings re-runs only when
  its input slot changes, and releasing a sub-service instance no longer copies every registered instance.
- **Documentation & repo polish:** new top-level README, `docs/` information architecture
  (getting-started, concepts, security, reference, contributing), `SECURITY.md`, `CONTRIBUTING.md`,
  `CODE_OF_CONDUCT.md`, and GitHub repo metadata files.
- **BREAKING - public de-brand:** over-branded public types had the redundant `DotBoxD` prefix
  stripped now that their namespace already conveys the brand. The wire format is unchanged; only
  the .NET type names changed. Renames:
  `DotBoxDDotBoxDRpcMessagePackIpc` → `RpcMessagePackIpc` (also fixes a double-brand bug);
  service exceptions in `DotBoxD.Services.Exceptions`:
  `DotBoxDRpcException` → `ServiceException`,
  `DotBoxDRpcNotFoundException` → `ServiceNotFoundException`,
  `DotBoxDRpcTimeoutException` → `ServiceTimeoutException`,
  `DotBoxDRpcProtocolException` → `ServiceProtocolException`,
  `DotBoxDRpcConnectionException` → `ServiceConnectionException`,
  `DotBoxDRpcRemoteException` → `RemoteServiceException`;
  `DotBoxDRpcQueueFullMode` → `QueueFullMode`;
  `DotBoxDJsonImporter` → `JsonImporter`, `DotBoxDJsonExporter` → `JsonExporter`,
  `DotBoxDJsonSchemas` → `JsonSchemas`;
  `DotBoxDServiceRegistry` → `GeneratedServiceRegistry`,
  `DotBoxDGeneratedService` → `GeneratedService`, `DotBoxDGeneratedMethod` → `GeneratedMethod`,
  `DotBoxDGeneratedParameter` → `GeneratedParameter`, `DotBoxDGeneratedReturnKind` → `GeneratedReturnKind`;
  `DotBoxDNamedPipeOptions` → `NamedPipeTransportOptions`;
  `DotBoxDPluginAnalyzer` → `PluginAnalyzer`, `DotBoxDPluginPackageGenerator` → `PluginPackageGenerator`.
  Sanctioned public brand entry points are unchanged: `[RpcService]` / `RpcServiceAttribute`,
  `[RpcMethod]` / `RpcMethodAttribute`, `DotBoxDGenerated`, `DotBoxDGeneratedExtensions`,
  `DotBoxDInfo`, `DotBoxDServicesInfo`, and all `DotBoxD.*` assembly/namespace names.
- **Fixed:** an `RpcHost` whose start token was cancelled can be started again after `StopAsync`, and a stop
  that failed in that state can be retried. The host no longer calls the listener's `StopAsync` while it holds
  its lifecycle lock, and a start token callback that waits for `StartAsync` or `StopAsync` no longer deadlocks.
  A listener's own `StopAsync` must not wait for the host's `StopAsync` or `DisposeAsync`.
- **Host-service audit records:** a host-service write is now audited as soon as the host method has completed.
  **Behaviour change:** when the call fails after that (cancellation, deadline, or a result that cannot be converted),
  the trail holds the success record of the write followed by the failure. Before, only the failure was recorded. The
  failure record of any binding that had already recorded success now reads `binding failed after emitting its success
  audit`. An `entity:` resource id chosen by the kernel is recorded as `entity:[redacted]` when it holds control
  characters or looks like a secret, or is longer than 256 characters. An asynchronous write that is still pending when the run is
  cancelled or times out is recorded only as failed, as before.
- **`LiveUpdateMode.AsyncSet`:** repeated events no longer queue one background task each while a live-setting update
  is slow. One update runs per settings type, with at most one follow-up that applies the latest values. Unless
  another commit came in between, an update no longer writes unchanged values back to the settings object they came
  from, which could undo a newer assignment.
- **Interpreter and worker results:** a call that recorded its success and then failed, for example because its return
  value had the wrong type, now keeps its error code and audit trail. Before, only quota, timeout and cancellation
  errors did, and the run reported `HostFailure` without either for the others. A parent host on an older version still
  reports `HostFailure` for such a result from a newer worker, so update the parent host first.
- **Audit trails of interpreted runs:** the check on an interpreted run's result no longer replaces the result and its
  audit trail with a bare `HostFailure` when a redacted plugin message is longer than the original, a grant is denied
  in the middle of the run, the host-call budget refuses a call, or a grant expires between a call and the end of the
  run. After a denial the trail holds the failed call; only compiled runs also keep the separate `PolicyDenied` record.
  A `log.*` or `host.message.send` call that fails before it writes its own record now stays in the trail as well.
  When the error text of an in-process interpreted run looks like it holds a secret, for example because the binding id
  contains `token`, or is over 1,024 characters, the run keeps its error code and audit trail; only the text (and an
  unsafe diagnostic id) is withheld. The check on worker results changes in the same way, except that a worker result
  with a denied capability or such an error text is still refused.

---

The entries below predate the DotBoxD rebrand and refer to the former ShaRPC API names. They are
retained verbatim as historical record (CHANGELOG is excluded from the rebrand-completeness gate).

## Unreleased (pre-rebrand, ShaRPC history)

- **BREAKING:** Removed the legacy `ShaRpcClient`, `ShaRpcServer` (and their builders /
  `IShaRpcClient` / `IShaRpcServer`), `ShaRpcPeer`, and `DuplexConnectionSplitter`. `RpcPeer`
  and `RpcHost` are now the only surface. The wire format is unchanged, so peers remain
  interoperable across versions - only the .NET API changed. Migrate
  `client.CreateXProxy()` → `peer.GetX()`, `serverBuilder.AddX(impl)` →
  `host.ForEachPeer(p => p.ProvideX(impl))`, and `ShaRpcPeer` → `RpcPeer`.
- **BREAKING:** The generated `Create…Proxy(IShaRpcClient)` and `Add…(ShaRpcServerBuilder)`
  extension methods were removed; the generator now emits only `Provide…(RpcPeer)` and
  `Get…(RpcPeer)`. The generated `ShaRpcGenerated.CreateProxy` factory now takes
  `IRpcInvoker` instead of `IShaRpcClient`.
- **BREAKING:** Removed the `IConnection` interface; `IRpcChannel` is now the sole transport unit.
  `IConnection` was a member-less alias of `IRpcChannel`, so migrating is a rename:
  `ITransport.Connection` and `IServerTransport.AcceptAsync` now return `IRpcChannel`, and custom
  transports implement `IRpcChannel` directly (the method bodies are unchanged).
- Added `RpcPeerOptions.MaxConcurrentInboundDispatch` (default 1) for bounded-concurrent
  inbound dispatch per connection: the default dispatches serially, and raising it admits up
  to that many concurrent dispatches while total in-flight inbound work stays bounded by
  `InboundQueueCapacity` + this value.
- Added `RpcPeerOptions.MaxInboundBytes` (default 64 MiB; `null` disables) to bound the total
  bytes of in-flight inbound request frames per peer. `InboundQueueCapacity` bounds frame *count*
  only, which alone permits up to `capacity × max-frame-size` bytes; this caps peak memory
  independent of frame size. A frame larger than the budget is still admitted when nothing else
  is in flight, so a single large request never deadlocks.
- Added a frame-read idle timeout to the TCP transport (`TcpConnection`, default 30s;
  `Timeout.InfiniteTimeSpan` disables), configurable via `TcpServerTransport.FrameReadIdleTimeout`
  and `TcpTransport.FrameReadIdleTimeout`. It tears down a connection whose in-progress frame read
  stalls (a slow-loris peer that declares a large frame then trickles or sends nothing), while
  leaving legitimately idle connections - those awaiting the next frame - untouched.
- **Fixed:** disposing an idle `RpcPeer`/`RpcHost` could deadlock on netstandard2.1 runtimes
  (.NET Framework, Unity/Mono) where an in-progress socket read ignores the cancellation token.
  `DisposeAsync` now closes the channel before awaiting the read loop.
- **Fixed:** `TcpConnection` now uses `ConfigureAwait(false)` on all I/O (removing a sync-context
  deadlock risk on GUI/Unity hosts), caches `RemoteEndpoint` so reading it after dispose no longer
  throws, and an outbound send racing dispose now surfaces `ShaRpcConnectionException` rather than
  hanging or leaking `ObjectDisposedException`.
- **Fixed:** a malformed request envelope with a null service name is now answered with
  `ServiceNotFound` instead of being mis-reported as an internal error; `InstanceRegistry(int)`
  validates its bound.
- Peer wait-mode inbound queues now bound retained request frames instead of staging
  excess requests in an unbounded intake queue.
- TCP tests and callers can bind `TcpServerTransport` to port `0` and read the assigned
  port from `LocalEndpoint` after start.
- `RpcPeerOptions.InboundQueueCapacity` docs now call out that `null` means an unbounded
  queue and should be reserved for trusted or externally bounded peers.
- Server-side exceptions that are not `ShaRpcException` now return a sanitized
  `Internal error.` / `ShaRpcInternalError` error payload instead of exposing the raw
  exception message and CLR exception type to remote callers.
