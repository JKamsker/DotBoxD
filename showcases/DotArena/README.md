# DotArena

A minimal multiplayer arena game that exists to show DotBoxD in a real, interactive setting
([issue #1615](https://github.com/JKamsker/DotBoxD/issues/1615)). Every player is a dot with a hidden power.
Perks and bots are **out-of-process plugins**. Their game logic runs either in their own worker process or
host-side as **verified, budgeted sandboxed IR**, never as plugin code inside the host.

```bash
dotnet run -c Release --project showcases/DotArena/src/DotArena.Server
```

The server prints two URLs:

```text
[dotarena] play:     http://localhost:5180/
[dotarena] operator: http://localhost:5180/operator.html#token=<random admin token>
```

Plugin workers run only inside the OS sandbox by default (see [Architecture](#architecture)). Windows 10 1709 or
later has it out of the box; Linux needs bubblewrap and a delegated cgroup v2 parent (see
[Verifying it](#verifying-it) for a one-line setup). On a Linux development machine without that setup, the
server refuses to start until you opt out for the trusted sample plugins with
`--DotArena:WorkerIsolation=Off`.

Open the play URL in a few browser tabs to get several players. Open the operator URL to start, stop, crash or
restart plugins, approve perks, change bot counts, switch the bots' sensing mode, and run the execution-mode
comparison.

## Game rules

- Everyone looks the same. Your own power is the only number you see.
- Power grows passively by **+2/s**.
- Click a dot inside your attack range to attack it. Every attack starts a **3 s** cooldown, shown as a ring.
- Or press **1–9**: each dot that enters your attack range takes the lowest free number and keeps it until it
  leaves the range or dies. This is a browser-side client plugin (`wwwroot/arena-hotkeys.js`). It registers with
  `window.DotArenaPlugins.push(fn)` and uses the small API `arena.js` exposes (`attack`, `onFrame`, `onDraw`,
  `toast`). It sees only what the frame already carries, and the server checks every attack as usual.
- Combat between attacker power **A** and defender power **D**:

| Outcome | Attacker | Defender |
|---|---|---|
| `A > D` | `A + floor(0.25·D)` | dies, respawns after 5 s |
| `A ≤ D` | `floor(0.5·A)` | `D − floor(0.2·A)` |

- Concurrent attacks are resolved by the host in arrival order, one command queue per tick.
- Public cues only: *cooling down*, *recently fought* and *just spawned*. Strength is never visible through size,
  colour or the wire protocol (see `Clients/FrameWriter.cs`; `FramePrivacyTests` asserts it).
- Pick up to two perks. Changes during combat (within 5 s of a fight) are deferred until the lock passes or
  you respawn.

| Perk | Effect | Where it runs |
|---|---|---|
| Speedster | +40 % speed, −25 % growth | host, sandboxed IR result hook |
| Rapid Strike | −33 % cooldown (min 1 s) | host, sandboxed IR result hook |
| Adrenaline | +30 % speed for 3 s after a fight | host, sandboxed IR result hook (situational) |
| Armor | surviving defender takes half damage | host, sandboxed IR combat hook |
| Piercing | failed attacks deal +10 points of damage | host, sandboxed IR combat hook |
| Scanner | shows *weaker / similar / stronger* hints nearby, plus a sandboxed UI panel | host, server extension (pushdown) + sandboxed UI |

Bots: **Hunter** chases recently fought or freshly spawned dots. **Coward** flees whatever is nearest.
**Opportunist** pounces on dots that just survived a fight, using a host-filtered event subscription. Neutral
*drifters* are host-side filler, not plugins.

## Layout

```text
showcases/DotArena/
  src/DotArena.Engine/          deterministic simulation, no DotBoxD dependency (the "game")
  src/DotArena.Contracts/       the plugin-facing world interface, hooks, events, capabilities, IPC DTOs
  src/DotArena.Server/          ASP.NET Core host: game loop, plugin hosting, player sockets, operator API, UI
  plugins/DotArena.Plugins.Perks/   perk rules, Scanner pushdown kernel, Scanner UI panel, unauthorized probe
  plugins/DotArena.Plugins.Bots/    bot behaviors, target-selection pushdown kernel, combat reaction
  benchmarks/DotArena.Reactions/    how long a player waits for a plugin's reaction
  tests/DotArena.Tests/         engine rules, privacy, authorization, policy and catalog tests
```

## Architecture

```text
 Browser (players)          Browser (operator)
   │ WebSocket /ws            │ HTTP /api/operator/* (X-Admin-Token)
   ▼                          ▼
┌───────────────────────────── DotArena.Server (host process) ─────────────────────────────┐
│ PlayerSocket ─► command queue ─► ArenaWorld.StepAsync (20 Hz, single writer) ─► snapshot │
│                                    │  perk stat / combat queries                          │
│                                    ▼                                                      │
│                 PerkHookRules ─► PluginServer.Hooks.FireAsync  ◄── verified IR (perks)   │
│ GameLoop ─► Subscriptions.Publish(CombatResolvedEvent) ──filter IR──► bots worker         │
│ ArenaWorldAccess (IArenaWorld) ◄── RPC calls / server-extension IR, gated by capabilities │
│ PluginSupervisor ×2: launch in the OS sandbox, connect, kill, clean up owned state        │
└──────────────┬───────────────────────────────────────────────┬───────────────────────────┘
  one channel  │ (control, world, registry)   one channel  │ (control, world, registry)
               ▼                                               ▼
  ┌─ OS sandbox ───────────────────┐              ┌─ OS sandbox ───────────────────┐
  │ DotArena.Plugins.Perks (worker)│              │ DotArena.Plugins.Bots (worker) │
  └────────────────────────────────┘              └────────────────────────────────┘
```

Each worker runs in DotBoxD.Isolation's OS sandbox: a Less Privileged AppContainer inside a Job Object on
Windows, bubblewrap inside a cgroup on Linux. It has no network, sees only the .NET runtime and its own
directory, cannot start child processes, and the OS caps its memory and its CPU rate. The channel is the worker's standard
input and output, authenticated by a per-launch secret before any RPC is accepted. `DotArena:WorkerIsolation`
selects:

- `Required` (the default): every worker runs in the sandbox. If the machine fails the sandbox preflight the server
  does not start. A failed sandboxed launch is retried once, still in the sandbox, and then the worker is not
  started.
- `Auto`: the host decides once, at startup. If the preflight passes it behaves exactly like `Required`; if not,
  every worker runs as a plain process and the operator page says so. A failed sandboxed launch is never retried as
  a plain process, so a plugin cannot escape the sandbox by failing its own startup.
- `Off`: plain child processes, for debugging trusted plugins only. A plain worker runs as the server's account
  with its environment, files and network.

Linux needs bubblewrap, seccomp, an unprivileged host account and a delegated cgroup v2 parent with the memory,
pids and cpu controllers in `DOTBOXD_WORKER_CGROUP_PARENT`; see [`samples/CapabilityBroker`](../../samples/CapabilityBroker/README.md) for a
setup.

### Where each piece of code runs

| Code | Written in | Runs in |
|---|---|---|
| `PerkRules` (`.On<…>().Where(…).Register(…)`) | plugin project | **host**, as verified IR, on every stat refresh / combat |
| `ScannerKernel` (`[ServerExtension]`) | plugin project | **host**, as verified IR, one call per scan round |
| `ScannerPanel` (`UiBuilder` + `[UiLocalHandler]`) | plugin project | **host**, validated UI package + IR handlers, rendered by Blazor |
| `TargetSelectionKernel` (`[ServerExtension]`) | plugin project | **host**, as verified IR, in pushdown mode |
| `Reactions` filter and projection (`.Where(e => !e.DefenderKilled).Select(e => new WeakenedSighting(…))`) | plugin project | **host**, as IR; only the projected sighting goes to the worker |
| `Reactions` body (`RunLocal`), `BotBrains`, `BotLoop` | plugin project | **bots worker process** |
| `UnauthorizedProbe` | plugin project | worker + host; both attempts are denied |
| Combat, movement, growth, respawn, perk composition | `DotArena.Engine` | host, plain C# |

## DotBoxD features shown

| Feature | Where |
|---|---|
| **Call**: typed RPC from worker to host | `IArenaWorld` (`Contracts/World`), served by `Plugins/Services/ArenaWorldAccess.cs`; bots in the simple-API and batch-endpoint modes |
| **React**: host-filtered event subscription | `plugins/…Bots/Runtime/Reactions.cs`, published by `Game/GameLoop.cs` |
| **Extend**: server extension (pushdown) | `ScannerKernel`, `TargetSelectionKernel`; installed in `Plugins/Services/ArenaControlService.cs` |
| Result hooks with host-side composition | `Contracts/Hooks/PerkHooks.cs`, `plugins/…Perks/Perks/PerkRules.cs`, `Plugins/Hosting/PerkHookRules.cs` (answers bounded to ±100, then clamped) |
| Capabilities: allow and deny | `Contracts/World/ArenaCapabilities.cs`, `Plugins/Hosting/ArenaPolicy.cs` (grants only what the IR needs *and* the plugin is allowed), `Plugins/Services/ArenaGatekeeper.cs` (RPC side) |
| Resource budgets | `Plugins/Hosting/ArenaPolicy.cs` (`ArenaLimits`): per-run budgets by kind (perk hooks 20 k fuel / 5 ms, subscription filters 50 k / 50 ms, server extensions 5 M / 2 s), plus the protections in [Bad and malicious plugins](#bad-and-malicious-plugins) |
| Plugin lifecycle | `Plugins/Lifecycle/PluginSupervisor.cs`: start, graceful stop, kill (crash), restart; owned perks, bots and panels are withdrawn on disconnect |
| Sandboxed UI | `plugins/…Perks/Scanner/ScannerPanel.cs`, `Plugins/State/UiPanelRegistry.cs`, `Components/PluginPanel.razor` |
| Operator metrics | `Operator/ArenaMetrics.cs`, `Plugins/Lifecycle/CountingTransport.cs` (bytes and frames at the transport) |

### Capability grants

| Capability | perks | bots | Meaning |
|---|:-:|:-:|---|
| `arena.dot.read.handle` | ✓ | ✓ | `Dots.Get(id)` handle |
| `arena.dot.read.nearby` | ✓ | ✓ | ids near an observer, radius-capped |
| `arena.dot.read.public` | ✓ | ✓ | public cues only, never power |
| `arena.scan.reveal` | ✓ | | publish a strength band, only for a Scanner holder and only for a perk the plugin owns |
| `arena.perk.offer` | ✓ | | offer perks and their UI panels, and install the hooks that compute them (hooks run inside the tick) |
| `arena.bot.read.self` / `.sense` / `arena.bot.write.intent` | | ✓ | own bots only |
| `arena.admin.read.power` | ✗ | ✗ | exact power; never granted. The perks plugin tries it on purpose, and both the sandboxed and the RPC attempt show up as denials in the operator panel |

The dot reads are arena-wide on purpose, like a spectator's view rather than one player's: any dot id can be the
observer of `NearbyAsync` or the target of `GetPublicAsync`. A plugin granted `arena.dot.read.nearby` and
`arena.dot.read.public` can therefore map every dot's position and public combat cues, including dots outside any
one player's view radius. That is what the Scanner kernel needs (it scans around every Scanner holder) and what the
bots need to hunt. Treat those two grants as "sees the whole public board"; hidden power never leaves the host.

## Execution-mode comparison

A host's author can't foresee what every plugin will need, so a host usually offers a simple API: read a bot, list
the dots near it, read a dot. A plugin that combines those calls over RPC pays for every round trip. Pushdown lets the
plugin ship its own logic to the host and combine the same calls there, without the host adding anything for it.

The bots plugin can sense in four modes, switchable live from the operator panel:

1. **Simple API**: per bot, `GetSelfAsync`, then `NearbyAsync`, then one `GetPublicAsync` per neighbour. All bots run
   at once, but each bot still waits for three round trips in a row.
2. **Simple API, tuned client**: asks for every bot and its neighbours at once and reads each dot only once. Two
   round trips in a row remain, because the first answers decide which dots to read.
3. **Pushdown**: one `SelectTargetsAsync` per 64 bots, sent at once. The plugin's own selection loop runs host-side as
   sandboxed IR over the same simple calls, and only the selections come back.
4. **Purpose-built batch endpoint**: one `SenseBatchAsync` per 64 bots, sent at once. The host returns raw public
   state, and selection runs in the worker. This is a reference point, not a fair alternative: it exists only because
   this host's author also wrote this plugin and knew exactly what it reads.

**Run comparison** pauses the simulation so all modes see the identical world. It runs a warm-up pass, then N timed
passes per mode. Each mode's selections get an FNV checksum, and the host marks the run *identical* only if every mode
produced the same selections. Timings are measured in the bot worker. Round trips are counted by the worker; bytes and
frames are counted at the host transport. The worker waits between passes so that DotArena's limit of 4,000 frames per
second per worker isn't part of the measured time. It waits the same way in live play, so with many bots the
simple-API modes make decisions less often: a pass at 166 bots uses up about 0.4 s of that limit. A single
pass with more than 4,000 calls still runs into the limit, and its time includes the wait.

The workers run on the same machine as the host. To see what round trips cost when they don't, start the server with
`--DotArena:SimulatedPingMs=30`. Every frame between the host and its workers then arrives half a ping later. This
adds delay only; it does not simulate limited bandwidth, jitter or packet loss. The largest ping is 200.

Median time per pass on an AMD Ryzen 9 3900X (24 logical CPUs), Linux 6.8, .NET 10, Release, worker isolation off:

| Mode | Round trips, 28 / 166 bots | 28 bots, local | 166 bots, local | 28 bots, 30 ms ping | 166 bots, 30 ms ping |
|---|---|---:|---:|---:|---:|
| Simple API | 96–177 / 1 236–2 153 | 2.1 ms | 17.0 ms | 94 ms | 107 ms |
| Simple API, tuned client | 87–110 / 469–491 | 2.0 ms | 6.2 ms | 63 ms | 69 ms |
| **Pushdown** | 1 / 3 | **0.43 ms** | **2.3 ms** | **31 ms** | **33 ms** |
| *Reference: purpose-built batch endpoint* | 1 / 3 | 0.26 ms | 1.5 ms | 31 ms | 33 ms |

(Local: 32 comparisons per size across four server starts. 30 ms: 15 per size across three. Each comparison ran 10
passes per mode, after the bots had sensed live in every mode for 20 seconds. Times move between sessions on a shared
machine, and the world changes between comparisons, so compare modes within one run.)

**What this shows.** Every comparison produced identical selections in all modes.

- **Against the simple API, pushdown was faster in all 94 comparisons.** Over a 30 ms ping it takes one round trip
  where the simple API needs two or three in a row, so it is 2 to 3 times as fast. A client can
  only avoid the second wait by guessing which dots to read. On a local pipe pushdown is typically 2.7 to 7 times as
  fast, because it also saves the cost of the calls themselves.
- **The purpose-built endpoint shows what is left to gain.** Locally, pushdown typically takes 1.6 to 1.7 times as long: each
  sandboxed host-binding call is checked, metered, marshalled and audited, which costs 0.3–0.7 µs per call. At 30 ms
  the difference is typically below a millisecond. To get there, the host's author has to write, secure and
  maintain an endpoint for each plugin's needs, and ship it before the plugin can use it.
- **Pushdown isn't free for the host.** The selection logic uses the host's CPU instead of the worker's, which is why
  it is sandboxed, metered and limited.

Use the operator panel to measure your own setup instead of trusting a headline number.

Early versions of this comparison showed pushdown at 12–17 ms per pass for 28 bots. That was the interpreter: the
kernel's `list.empty` of the 16-field `BotSelection` record failed compiled-code verification, and the host
silently fell back to the interpreter on every call. Building `DotArena.slnx` in Release also built the
framework in Debug. Both are fixed. To time one host-binding call in isolation, run
`dotnet benchmarks/DotBoxD.Kernels.Benchmarks/bin/Release/net10.0/DotBoxD.Kernels.Benchmarks.dll --probe-host-binding-calls`.

## Reaction benchmark: from one player's action to the plugin's answer

The comparison above times a plugin's own work. This one times what a player notices:

```text
player acts -> server -> event -> plugin -> plugin reads the world -> plugin acts -> server -> player sees it
```

A player asks for advice. The server raises a generic event, and a plugin looks at up to 49 nearby dots through the
simple API (two reads per dot, 100 in total), picks the least crowded one and sends the player a message.

```bash
dotnet run -c Release --project showcases/DotArena/benchmarks/DotArena.Reactions
```

The player's connection has a simulated ping of 30 ms. Median time until the player sees the reaction, on the same
machine as above:

| The plugin... | on the server's machine | 30 ms away |
|---|---:|---:|
| *no plugin: the server answers itself* | *30 ms* | *31 ms* |
| makes 100 calls, one after another | 36 ms | 3 161 ms |
| makes 100 calls, as many as possible at once | 32 ms | 124 ms |
| makes one pushdown call | 32 ms | 92 ms |
| gets an enriched event and makes one more call | 31 ms | 92 ms |
| **gets an enriched event** | **31 ms** | **62 ms** |

An *enriched event* already carries the result. The plugin's `Select` has a loop in it that runs on the server for
each event (see `Plugin/AdvisorPlugin.cs`), so the plugin has nothing left to ask for.

The same with 500 players' requests per second for 10 seconds:

| The plugin... | on the server's machine | 30 ms away | failed | server CPU per request |
|---|---:|---:|---:|---:|
| *no plugin* | *31 ms* | *31 ms* | 0 | *0.9 ms* |
| makes 100 calls, one after another | 36 ms | 3 389 ms | 0 | 8.6 ms |
| makes 100 calls, as many as possible at once | 33 ms | 129 ms | 0 | 5.8 ms |
| makes one pushdown call | 32 ms | 95 ms | 0 | 1.8 ms |
| gets an enriched event and makes one more call | 32 ms | 96 ms | 0 | 1.7 ms |
| **gets an enriched event** | **32 ms** | **63 ms** | 0 | **1.6 ms** |

(Server CPU is from the run with the plugin on the server's machine. It includes the simulated player, which is most of
the 0.9 ms in the first row. The machine was in use by other programs, so read small differences as noise.)

**What this shows.**

- **Over a network, round trips decide.** Each one adds the plugin's ping. An enriched event needs none beyond its own
  delivery and the plugin's answer.
- **On one machine the player hardly notices.** All approaches are within about 6 ms of each other. What differs is the
  server's work: without the baseline, 100 calls at once cost it seven to eight times the CPU of an enriched event.
- **A pushdown call and an enriched event cost the server about the same.** The enriched event saves the round trip. The
  pushdown call is the better choice when the plugin only sometimes needs the data, because the enriched event is
  computed for every event that passes the subscription's filter.

**Limits.** A game limits what one plugin may do to the server. This benchmark lifts those limits so that they don't
decide the result: no cap on frames, bytes or host time per second, and a large sandbox budget per event. With DotArena's
normal limits, the approaches with 100 calls would be slowed down at about 40 requests per second. One limit is left, the
4 096 calls a plugin's connection may have waiting. At 1 000 requests per second with the plugin on the server's machine,
1.3% of the requests that made 100 calls at once failed on it. None of the others failed.

The benchmark starts its own small host with DotArena's world, API and capability checks. The game itself doesn't give
event kernels access to the world yet, so its own plugins can't enrich events this way.

## Stress scenario (engine only)

```bash
dotnet showcases/DotArena/src/DotArena.Server/bin/Release/net10.0/DotArena.Server.dll --headless --entities 100,1000,5000 --ticks 600
```

Same machine as above, seed 1615, 600 measured ticks after 100 warm-up ticks, drifters attacking each other:

| Entities | mean ms/tick | p95 | p99 | max | sustainable ticks/s | attacks |
|---:|---:|---:|---:|---:|---:|---:|
| 100 | 0.068 | 0.125 | 0.255 | 1.0 | 14 676 | 185 |
| 1 000 | 0.508 | 1.126 | 1.889 | 3.0 | 1 969 | 3 253 |
| 5 000 | 1.682 | 4.188 | 16.556 | 20.9 | 595 | 16 381 |

The target is 20 ticks/s (a 50 ms budget). With 5 000 entities p99 stays well inside the budget, and the tail
comes from the busiest combat ticks. These are host simulation numbers without plugin hooks. Live hook cost
is shown in the operator panel (*perk hook calls / total ms*).

## Verifying it

```bash
dotnet test showcases/DotArena/tests/DotArena.Tests -c Release
dotnet showcases/DotArena/src/DotArena.Server/bin/Release/net10.0/DotArena.Server.dll --smoke
```

On Linux the sandbox needs bubblewrap and a delegated cgroup v2 directory with the memory, pids and cpu
controllers in `DOTBOXD_WORKER_CGROUP_PARENT`. With systemd, a user scope provides one:

```bash
systemd-run --user --scope -p Delegate=yes bash -c '
  cg=/sys/fs/cgroup$(cut -d: -f3 /proc/self/cgroup)
  mkdir -p "$cg/host" "$cg/workers" && echo $$ > "$cg/host/cgroup.procs"
  echo "+memory +pids +cpu" > "$cg/cgroup.subtree_control"
  DOTBOXD_WORKER_CGROUP_PARENT="$cg/workers" exec dotnet \
    showcases/DotArena/src/DotArena.Server/bin/Release/net10.0/DotArena.Server.dll --smoke'
```

The smoke run (also run in CI, in the Windows and the Linux sandbox) launches both workers without a web server. It checks:

- the Speedster and Armor IR rules
- Scanner pushdown hints
- both capability denials
- live bot steering via Call and React
- the comparison producing identical selections
- killing the bots worker while the game keeps running, then restarting it
- a graceful perks stop that reverts every modifier

Pass e.g. `--DotArena:Bots:hunter=150` to run it with more bots.

## Writing a new perk

1. Add a descriptor to `plugins/…Perks/Perks/PerkCatalog.cs`, for example `new("berserk", "Berserk", "…")`.
2. Add a rule in `PerkRules.cs`. It is ordinary C# that the analyzer lowers to IR:

   ```csharp
   hooks.On<PerkCombatContext>()
       .Where(c => c.PerkId == "berserk" && c.IsAttacker && c.AttackerWon)
       .Register(c => new PerkCombatResult { Success = true, KillRewardPoints = 10 }, priority: 10);
   ```

3. Build and restart the perks plugin from the operator panel. The perk shows up for approval and players can
   equip it.

The host decides when the hook fires and how answers compose. It bounds each answer and clamps the sum to the
ranges in `ArenaConfig`. A buggy or hostile rule can at worst produce a clamped modifier for its own perk. It
cannot read power it was not given, and it cannot slow the game down (see the next section).

## Writing a new bot behavior

1. Add a name to `BotBrains.All` and a branch in `BotBrains.Decide`. The decision gets one `BotSelection`
   (own position and power, chosen target, nearest dot) and returns a `BotIntent`.
2. The host spawns bots for every registered behavior at the count the operator sets, and despawns them when
   the plugin disconnects. Intents for bots the plugin does not own are dropped, and attacks go through the
   same validation as a human's.

## Bad and malicious plugins

A plugin may be buggy, slow, or written to hurt the host. None of that should cost other players their game.
DotArena assumes the worst about everything a plugin sends or installs and bounds it. A plugin that misbehaves
can only degrade its own features, and one that keeps overusing the host is stopped.

| What a plugin could try | What bounds it |
|---|---|
| A perk rule that loops or is slow, inside the 20 Hz tick | Each hook run gets 20 k fuel, 16 host calls and 5 ms, and a plugin may install at most 8 hooks. All hooks together get 10 ms per tick (`PerkTickBudget`), split between the plugins that provide active perks. A plugin that uses up its share loses its own perks for the rest of that tick: dots holding them keep their current modifiers until a later tick, and the tick's remaining fights leave those perks out. Other plugins' perks keep working. The share is checked before every hook the plugin installed, so one evaluation cannot run all of them past it, and re-sending an unchanged loadout does not buy another evaluation. |
| Offering perks without being a perk provider | Offering perks or panels and installing hooks needs `arena.perk.offer`, which only the perks plugin is granted. A perk the operator revoked stays revoked until the operator approves it again; a new offer or a plugin restart does not bring it back, even with `ApprovedPerks: ["*"]`. |
| Answering for another plugin's perks (a catch-all hook with a high priority) | Only the plugin that owns a perk may answer for it: `PerkHookRules` passes DotBoxD's `ResultHookDispatchOptions.KernelFilter`, which admits only kernels installed by the perk owner's session, whatever the other hooks' priority. |
| Taking over another plugin's perk or bot behavior while that plugin restarts or races it at startup | A perk id or behavior name belongs to one plugin for the host's lifetime (`Plugins/State/NameClaims.cs`). It is never released when the plugin stops, crashes or is quarantined, and the built-in ids are reserved in configuration (`DotArena:Plugins[].Perks` / `Behaviors`) before any plugin connects. Without this, the newcomer would inherit the operator's approval, the players who equipped the perk, its UI panel and the bots spawned for the behavior. |
| A perk hook that waits on the plugin process (`RegisterLocal` / `RunLocal` on a hook) | Rejected at install. Hooks must be fully sandboxed because the tick must never wait for a plugin. |
| An expensive subscription filter, or a plugin that never answers its `RunLocal` pushes | 50 k fuel and 50 ms per filter run. Each push times out after 2 s. DotBoxD delivers one event to every plugin's handlers in turn, so after a push times out the host does not wait for that plugin again for 5 s (its events are dropped, `Plugins/Hosting/KernelWiring.cs`), and three such incidents quarantine it. The time a plugin takes to answer pushes also counts as host time for its cost guard, so one that answers every push just inside the deadline is stopped within seconds. DotBoxD also keeps at most 64 deliveries in flight per subscription and drops the rest for that plugin only (`SubscriptionOverflowException`). |
| Installing kernels under another plugin's kernel ids, so its installs fail (whether it is running, restarting or not started yet) | Each plugin's session gets its own kernel id namespace, its configured name (DotBoxD's `PluginSessionOptions.KernelIdNamespace`). A kernel id names one kernel per namespace, so another plugin's kernels never meet this plugin's ids, whichever plugin installs first. Plugin names must be unique; the host refuses to start otherwise. |
| Heavy pushdown calls in parallel | 5 M fuel and 2 s per run, arguments of at most 64 KB checked before decoding. At most 2 runs per plugin at once, at most 8 concurrent requests and 8 MB of buffered requests per connection. |
| Calling often instead of calling heavily | A cost guard (`Plugins/Lifecycle/PluginCostGuard.cs`) sums, every second, the sandbox time and failed runs of the plugin's kernels (`InstalledKernel.Usage`), the host time of its installs, and the host time spent serving its direct world calls. After 3 seconds in a row over 500 ms or 100 failures, or more than 3 s in any 10 s (so resting a second between bursts does not reset anything), the plugin is stopped and shown as **Quarantined**. Calls that fail, or that the host refused (no capability, over a rate limit), count as failed runs, so a plugin cannot keep the host busy for free with calls that only fail. Only the bot plugin answering an operator-requested comparison is exempt, and only during that comparison's own pause. |
| Installing many kernels or huge packages | Limits sized to what the real plugins need: at most 12 kernels and 8 hooks per session, 32 install attempts counting failed ones, 32 K characters and 32 functions per package (the real packages are 2-7 KB with 1-2 functions). |
| Pinning host memory through live settings | At most 8 live settings per package and per update, 1 024 characters per value, checked before the value is stored. |
| Deep or huge IR | DotBoxD rejects call chains deeper than 256 functions before any recursive analysis (`E-CALL-DEPTH`), checks the remaining stack while it validates and compiles (`E-IR-DEPTH`), and bounds the nesting of inferred types and what an error message spells out, so a crafted package can neither overflow the host's stack nor turn a few kilobytes into gigabytes of diagnostics. Compiled kernels are compiled to native code at install, not on their first run inside the tick. |
| Flooding intents, sensing calls or registrations | Intents are coalesced to the latest per bot and applied once per tick. Sensing ignores repeated ids and takes at most 256 per call. A plugin registers at most 16 bot behaviors, 32 perks, one panel per perk, and only the three known sensing modes are recorded, only from a plugin granted bot intent, and only with numbers the operator page can show (a NaN in a report would otherwise break the operator's state endpoint). Offers (perks, panels, bot behaviors) are limited to 2 per second and world scans to 10 per second per plugin, and only a plugin granted bot intent can own bot behaviors. |
| Making the host resend data to every player | Re-offering unchanged perks does not bump the catalog version, and the catalog is serialized once per version for all players. Re-offering an identical UI panel keeps its generation, so viewers do not reinstall it; a different panel for the same perk is accepted at most once per 10 s. A panel is installed and refreshed once on the host before it is accepted, so a package that cannot be installed or refreshed at all is refused when offered, not in every viewer's session. Panels may only display (stack, grid, border, text, button, progress bar; no text boxes) and hold at most 8 kernels, 64 nodes and 512-character strings in 32 KB; each kernel run gets 20 k fuel, 16 host calls and 25 ms, and a whole refresh 100 ms. A panel that fails three passes in a row for a viewer is taken down for that viewer until the plugin offers a new one. The time installs and refreshes take, for every viewer, and their failures are charged to the plugin's cost guard; kernel runs a viewer triggers by clicking are limited to 10 per second per viewer. |
| Keeping a panel on screen after the plugin was stopped or its perk revoked | The loop that takes a viewer's panel down handles every failure of the plugin's package inside the pass that hit it, so nothing the package does can end it. |
| Flooding the log or stderr | Every operator log line is cut to 300 characters. Each source (a plugin, or a host prefix) keeps its own newest lines and may add 10 per second, so one plugin cannot push other plugins' or the host's lines out; perk and hook faults are attributed to the owning plugin (subscription faults still share one source). A worker's stderr (its stdout is the RPC channel) is read with a fixed buffer and cut at 1 KB per line (a newline-free stream cannot grow host memory), and 20 lines per second are kept. The host parses at most 32 K characters of stderr per second (`Plugins/Lifecycle/OutputPacer.cs`); past that it stops reading for the rest of the second, so the worker blocks on its own pipe, and a worker over that rate for 5 seconds in a row is quarantined. Plugin-supplied ids are trimmed before they are logged and never echoed back. Control characters and Unicode direction overrides in anything a plugin wrote are replaced before a line is printed or logged (`Operator/PlainText.cs`), so a plugin cannot rewrite the host's console with terminal escape sequences. |
| Holding RPC handles | `IDot` handles are disposable and released on dispose. Each connection holds at most 1 024, and all are dropped on disconnect. A handle needs the dot-handle capability and an id of at most 64 characters, so 1 024 handles stay small. |
| Un-pausing the world | Only the plugin that drives bots can finish a comparison, only once, and only a comparison pause; an operator pause is never lifted by a plugin. The pause also ends by itself after 30 s. |
| The worker process itself (memory, files, network, child processes, CPU) | Runs in the OS sandbox (see [Architecture](#architecture)): memory capped at 1 GB and CPU capped at one core by the OS (a cgroup quota on Linux, a Job Object rate cap on Windows; on Linux the memory cap is also the address-space limit, so the worker's .NET heap is held to an eighth of it and its thread stacks to 1 MiB to leave the runtime room), no network, no files outside the runtime and its own directory (on Linux it also sees the system library directories, read-only), nothing it can write (its scratch space is capped at 0, see the known limits), no child processes. By default a worker that cannot be sandboxed is not started, and a failed sandboxed launch is never retried as a plain process. A plain worker (only with `Off`, or `Auto` on a machine without a sandbox) is not contained: only its main process's memory is sampled each second, and it is quarantined over the cap. |
| Connecting in another plugin's place | There is no named pipe to find: every worker, sandboxed or not, is reached only through its own standard streams after it proves a secret generated for that launch. |
| Finishing comparisons, or flooding them | `CompleteComparisonAsync` needs the bot-intent capability and is rate-limited; only the pending comparison can be finished, once. |
| Flooding the connection itself (cheap calls, junk frames, huge payloads) | The host reads at most 4 000 frames and 1 MB per second from a worker (4 MB burst; live play uses under 50 frames and 10 KB); past that it waits before reading on, so the worker is slowed down and the host's decode and dispatch cost stays bounded. The operator page shows how long each plugin was slowed. Frames over 1 MB, stream frames and more than 20 000 frames per second drop the connection. |

`tests/DotArena.Tests/Server/Security/PluginAbuseTests.cs`, `PluginFloodTests.cs`, `HostHardeningTests.cs`, `WorkerContainmentTests.cs`,
`WorkerTrafficLimitTests.cs` and `Engine/Perks/PerkBudgetTests.cs` pin these bounds; the smoke run fails if the sandbox is available but a worker
started outside it.

Browsers are untrusted too: anyone can load the page. `Clients/` bounds what an anonymous client can make the
server hold:

| What a browser could try | What bounds it |
|---|---|
| Loading the page in a loop to mint player tokens | Unused tokens expire after 2 minutes and at most 4 096 are kept; the oldest go first. |
| Joining many players | At most 64 players (`DotArena:MaxPlayers`) and 8 per client address (`MaxPlayersPerAddress`). The recorded tick time includes building every player's frame, so the operator sees the real cost. |
| Opening many WebSockets or Blazor circuits | At most 512 long-lived connections in total and 16 per address (`MaxConnections`, `MaxConnectionsPerAddress`); more get 429. |
| Never reading frames | The 4-frame queue drops the oldest frame; a player whose queue stays full for 30 frames (3 s) is disconnected. |
| Opening the plugin panel many times from one page | One live panel (and its sandbox) per player; other circuits for the same token show "open in another tab". |
| Bad messages, floods, script in names | Messages over 1 KB close the socket, inputs are limited to 60 per second, names are cut to 16 letters and digits, and every client renders text with `textContent` or canvas `fillText`, never as HTML; the Content-Security-Policy would refuse inline script even if some did. |

The operator API is guarded by the admin token in the `X-Admin-Token` header. The default URL is plain HTTP on
`localhost`, so the token never leaves the machine. The API answers 403 to any request that is neither HTTPS nor
from a loopback address, so a server exposed over plain HTTP cannot leak the token. To operate it remotely, give
Kestrel a certificate (`--urls https://…`) or put it behind a TLS-terminating reverse proxy on the same machine.

Known remaining limits:

- A worker has nowhere to write. DotArena sets `IsolationProfile.MaxScratchBytes = 0` (`ArenaLimits.WorkerScratchBytes`):
  on Linux its `/tmp` is an empty read-only tmpfs, and on Windows the AppContainer's data folder (its `TEMP`), which
  Windows otherwise gives the worker full control of, is made read-only to it before it starts, so a worker cannot
  fill the host's disk. Windows cannot enforce a positive cap without administrator rights, so DotBoxD refuses one
  there rather than run uncapped. The AppContainer's per-profile registry key, if Windows creates one, is not
  covered; it is bounded only by Windows' hive size limit.
- On Windows the worker's Job Object sets a below-normal priority class. Where the host account may not set a job's
  priority class (`SeIncreaseBasePriorityPrivilege`), the job is created with every other limit and without the class
  (`WindowsJobLimits`, tested with a simulated refusal on every OS and against a real job on Windows). The CPU rate
  cap still holds, but the worker then runs at normal priority and can raise its own class.
- Every response carries a Content-Security-Policy (`Web/SecurityHeaders.cs`): scripts, styles, images and
  connections only from the server's own origin; no inline script, event handler attribute or `<style>` element; no
  `eval`, plugins, framing (`frame-ancestors 'none'`, plus `X-Frame-Options: DENY`) or form posts; `nosniff` and
  `no-referrer`. The one inline allowance is `style` attributes (`style-src-attr 'unsafe-inline'`): DotBoxD's Blazor
  renderer lays out the plugin panel with them, using only host-chosen tokens such as `display:flex` and checked
  numbers, never plugin CSS. The operator token (kept in `sessionStorage`) still shares the page's origin with plugin
  panels: the policy limits what an injection could do there, it does not separate the two.
  `Server/Web/SecurityHeadersTests.cs` checks the headers and that the served pages have no inline script or handler.
- RPC arguments are still decoded before the host's capability checks run. DotBoxD's element budget (64K per
  request on plugin connections) and the host's read pacing bound what that decode can cost.
- The same element budget now also covers a plugin's answers to calls the host makes into it and each item of a
  stream it sends: an over-budget answer fails that call and an over-budget item faults its stream, before either
  is decoded, and both count toward the protocol-error limit. Bytes nested inside an answer (such as a result
  hook's encoded value) are not element-budgeted, but the host's decoder caps them at 10 000 items, 64 levels of
  nesting, and the frame size.

## DotBoxD issues found and fixed

Building this showcase found these DotBoxD issues. They are fixed in DotBoxD itself, so the showcase uses the
plain framework API:

- **The generated facade hid its connection.** `[GeneratePluginServer]` facades now expose `ControlPlane` and
  `Connection`. The host provides `IArenaPluginRegistry` on the same connection as the control plane and the
  world, and the plugins get it with `server.Connection!.Get<IArenaPluginRegistry>()`.
- **A long hold died at the request timeout.** The facade's `HoldUntilShutdownAsync` now re-issues the hold when
  the bidirectional client's 10 s request timeout expires on a live connection. The workers wait on it
  (`PluginLifetime.UntilShutdown`), and the host releases it for a graceful stop.
- **Sub-service handles could not be released.** RPC already released a handle whose interface extends
  `IAsyncDisposable`, but the sandbox host-binding registration rejected such interfaces. It now skips the
  lifetime members, so `IDot : IAsyncDisposable` works for RPC and pushdown alike. Callers write
  `await using var dot = server.Dots.Get(id);`.
- **`Select(e => new Record(…))` failed on a generated registry.** The analyzer couldn't resolve the
  constructor because the registry type is generated in the same compilation. It now picks it by shape, and
  `Reactions` projects to a `WeakenedSighting` host-side.
- **Subscription delivery was unbounded**, and the host had no per-kernel cost figure. Both are fixed; see the
  previous section.
- **A deep call chain crashed validation.** A module whose functions call each other 20 000 deep overflowed the
  validator's stack and killed the host. Modules with a static call chain longer than 256 are now rejected
  (`E-CALL-DEPTH`).
- **A small package could cost gigabytes to reject.** A type inferred from nested `list.of` calls was never
  depth-checked, and every type mismatch rendered the whole type into its message. Inferred types are now bounded
  like declared ones, messages show types cut to 160 characters (`SandboxType.ToDisplayString`), and a validation
  failure spells out at most 32 diagnostics.
- **Validation could still overflow the stack.** The 256-function call-depth limit and the 64-level expression
  limit multiply; on a thread with a small stack a module inside both limits ended the process. The validator and
  compiler now check the remaining stack and fail the module (`E-IR-DEPTH`).
- **A worker's CPU was not bounded.** `IsolationProfile.MaxCpus` caps a worker's CPU rate on both platforms, and a
  Windows worker can no longer raise its own priority class above the host's.
- **A Linux worker could use up the host account's file watchers.** inotify, fanotify and POSIX message queues
  are charged per user, not per cgroup; the syscall filter now denies them.
- **A peer that stopped reading could grow the host's send backlog without bound.**
  `RpcPeerOptions.MaxPendingOutboundFrames` closes such a connection; the plugin profile sets it.
- **One plugin's hooks could answer for another's perk.** `ResultHookDispatchOptions.KernelFilter` limits a
  dispatch to chosen kernels; perk hooks run only kernels owned by the perk's plugin.
- **A slow local push stalled delivery.** `WireOptions.LocalPushTimeout` bounds the host's push callback.
- **Plugins could not use a host-provided channel.** Generated plugin-server builders gain `FromTransport`, which
  the workers use for their authenticated standard streams.
- **Untrusted peers could cost unbounded work.** DotBoxD now has a decoded-element budget per request, disconnects
  peers that keep sending invalid messages, requires each frame to arrive within a deadline, and stops a
  disconnect from waiting forever on stuck handlers. Plugin connections turn all of these on.
- **A host passing its own peer options lost the plugin profile.** Options replace `PluginConnectionHost`'s
  untrusted-peer limits rather than adding to them, and DotArena's own options had dropped the decoded-element
  budget, the protocol-error disconnect and the bounded drain. The profile is now public
  (`PluginPeerOptions.CreateDefault()`) and DotArena derives its options from it.
- **Streams could pin host memory.** A plugin could declare streams on any request and fill their credit windows
  (up to 64 GiB). Stream declarations must now match the called method, and buffered stream bytes are bounded per
  connection. A plugin session can also be capped in kernels and install attempts (`PluginSessionOptions`); DotArena
  sets both as a backstop to its own limits.
- **Many kernels evicted each other's compiled code.** Installed kernels compile at install and keep their
  compiled code outside the shared cache; the host's execution mode always wins over the package's.
- **Live settings could hold arbitrary data.** String values are capped by the policy's `MaxStringLength`, and a
  package declares at most 64 live settings.
- **Kernel ids were one namespace for every plugin.** A plugin that started first could install under another
  plugin's ids and block its installs. `PluginSessionOptions.KernelIdNamespace` gives each session its own namespace;
  DotArena uses the plugin's name.

Not included: a recorded GIF or video, and a Linux CI run of the end-to-end smoke (unit tests run on both
OSes).
