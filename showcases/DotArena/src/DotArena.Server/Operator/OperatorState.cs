using System.Diagnostics;
using DotArena.Contracts.Ipc;
using DotArena.Server.Game;

namespace DotArena.Server.Operator;

/// <summary>
/// Builds the operator panel's JSON view. Rates are computed from counter deltas between polls, so the panel's
/// refresh cadence is fully decoupled from the game tick. Each number states its scope (host vs worker).
/// </summary>
public sealed class OperatorState(ArenaRuntime runtime)
{
    private readonly object _gate = new();
    private long _lastAt = Stopwatch.GetTimestamp();
    private long _lastAttacks;
    private long _lastKills;
    private long _lastAllocated = GC.GetTotalAllocatedBytes();
    private Dictionary<string, (long FramesIn, long FramesOut, long BytesIn, long BytesOut)> _lastIpc = new(StringComparer.Ordinal);

    public object Build()
    {
        lock (_gate)
        {
            var now = Stopwatch.GetTimestamp();
            var seconds = Math.Max(0.001, (now - _lastAt) / (double)Stopwatch.Frequency);
            _lastAt = now;
            var m = runtime.Metrics;
            var attacks = Interlocked.Read(ref m.Attacks);
            var kills = Interlocked.Read(ref m.Kills);
            var allocated = GC.GetTotalAllocatedBytes();
            var rates = new
            {
                attacksPerSec = (attacks - _lastAttacks) / seconds,
                killsPerSec = (kills - _lastKills) / seconds,
                hostAllocMBPerSec = (allocated - _lastAllocated) / seconds / (1024 * 1024)
            };
            _lastAttacks = attacks;
            _lastKills = kills;
            _lastAllocated = allocated;
            return new
            {
                tick = runtime.World.Snapshot.Tick,
                paused = runtime.Gate.IsPaused,
                pauseReason = runtime.Gate.Reason,
                isolation = runtime.Isolation.Status,
                simulatedPingMs = runtime.Options.SimulatedPingMs,
                entities = Entities(),
                ticks = runtime.Metrics.Ticks(TimeSpan.FromSeconds(10)),
                targetTickRate = runtime.World.Config.TickRate,
                rates,
                totals = new { attacks, kills, rejections = m.Rejections.Total, clientFrames = m.ClientFrames, clientBytes = m.ClientBytes },
                rejections = m.Rejections.Snapshot(),
                perkHooks = new
                {
                    statCalls = m.PerkStatCalls,
                    combatCalls = m.PerkCombatCalls,
                    totalMs = Interlocked.Read(ref m.PerkHookTicks) * 1000.0 / Stopwatch.Frequency,
                    faults = m.PerkFaults,
                    budgetDeferrals = m.PerkBudgetDeferrals
                },
                security = new { denials = m.DenialCount, budgetFaults = m.BudgetFaults, recentDenials = m.Denials.Snapshot(), recentFaults = m.Faults.Snapshot() },
                plugins = Plugins(seconds),
                perks = runtime.Perks.All().Select(p => new { id = p.Perk.Id, name = p.Perk.Name, owner = p.Owner, approved = p.Approved }),
                bots = new { desired = runtime.Bots.Desired(), mode = runtime.Bots.Mode, modeName = SensingModes.Name(runtime.Bots.Mode), radius = runtime.Bots.SenseRadius },
                sensing = m.LiveSensing.OrderBy(s => s.Key).Select(s => Report(s.Value.Report, s.Value.At)),
                comparison = m.LastComparison is { } c
                    ? new { c.Id, c.Status, c.Entities, at = c.At, reports = c.Reports.Select(r => Report(r, c.At)) }
                    : null,
                lifecycle = m.Lifecycle.Snapshot(),
                pluginLog = m.PluginLog.Snapshot(),
                players = runtime.Players.Count
            };
        }
    }

    private object Entities()
    {
        var dots = runtime.World.Snapshot.Dots;
        return new
        {
            total = dots.Count,
            alive = dots.Count(d => d.Alive),
            humans = dots.Count(d => d.Kind == DotKind.Human),
            drifters = dots.Count(d => d.Kind == DotKind.Drifter),
            pluginBots = dots.Count(d => d.Kind == DotKind.PluginBot)
        };
    }

    private object[] Plugins(double seconds)
    {
        var next = new Dictionary<string, (long, long, long, long)>(StringComparer.Ordinal);
        var list = new List<object>();
        foreach (var plugin in runtime.Plugins)
        {
            var c = runtime.Metrics.For(plugin.Name);
            var current = (c.FramesIn, c.FramesOut, c.BytesIn, c.BytesOut);
            var last = _lastIpc.GetValueOrDefault(plugin.Name, current);
            next[plugin.Name] = current;
            list.Add(new
            {
                name = plugin.Name,
                state = plugin.State.ToString(),
                pid = plugin.ProcessId,
                isolated = plugin.Isolated,
                workerMb = plugin.WorkerMemoryBytes is { } bytes ? bytes / (1024 * 1024) : (long?)null,
                starts = plugin.Starts,
                since = plugin.Since,
                grants = plugin.Grants.Capabilities.Order(StringComparer.Ordinal),
                kernels = c.InstalledKernels,
                ipc = new
                {
                    framesIn = c.FramesIn,
                    framesOut = c.FramesOut,
                    bytesIn = c.BytesIn,
                    bytesOut = c.BytesOut,
                    framesPerSec = (c.FramesIn + c.FramesOut - last.FramesIn - last.FramesOut) / seconds,
                    kbPerSec = (c.BytesIn + c.BytesOut - last.BytesIn - last.BytesOut) / seconds / 1024,
                    throttledMs = TimeSpan.FromTicks(Interlocked.Read(ref c.ThrottledTicks)).TotalMilliseconds
                },
                extension = new
                {
                    calls = c.ExtensionCalls,
                    argBytes = c.ExtensionArgBytes,
                    resultBytes = c.ExtensionResultBytes,
                    hostMs = c.ExtensionHostTicks * 1000.0 / Stopwatch.Frequency
                },
                rpc = c.RpcCalls.OrderByDescending(r => r.Value).Take(12).ToDictionary(r => r.Key, r => r.Value, StringComparer.Ordinal)
            });
        }

        _lastIpc = next;
        return [.. list];
    }

    private static object Report(SensingReport r, DateTimeOffset at) => new
    {
        mode = r.Mode,
        name = SensingModes.Name(r.Mode),
        bots = r.Bots,
        iterations = r.Iterations,
        roundTrips = r.RoundTrips,
        roundTripsPerPass = r.Iterations == 0 ? 0 : r.RoundTrips / (double)r.Iterations,
        // JSON cannot carry NaN or infinity; reports are checked when stored, and this keeps the page alive regardless.
        msPerPass = r.Iterations == 0 || !double.IsFinite(r.ElapsedMs) ? 0 : r.ElapsedMs / r.Iterations,
        selections = r.Selections,
        checksum = r.Checksum.ToString("X16", System.Globalization.CultureInfo.InvariantCulture),
        at
    };
}
