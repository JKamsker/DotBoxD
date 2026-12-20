using System.Diagnostics;
using DotArena.Contracts.Events;
using DotArena.Server.Operator;

namespace DotArena.Server.Game;

/// <summary>
/// The fixed-step game loop. Each tick: step the authoritative world, publish combat/spawn events to plugin
/// subscriptions (filtered host-side by their lowered chains), and hand the tick to the client fan-out.
/// Timing is from the server clock only; the loop never catches up more than a few ticks after a stall.
/// </summary>
public sealed class GameLoop(ArenaRuntime runtime)
{
    private const int MaxCatchUpTicks = 3;

    public int TickRate => runtime.World.Config.TickRate;

    /// <summary>Runs in real time until cancelled.</summary>
    public async Task RunAsync(CancellationToken ct)
    {
        var period = Stopwatch.Frequency / TickRate;
        var next = Stopwatch.GetTimestamp();
        while (!ct.IsCancellationRequested)
        {
            var now = Stopwatch.GetTimestamp();
            if (now < next)
            {
                var waitMs = (int)((next - now) * 1000 / Stopwatch.Frequency);
                await Task.Delay(Math.Max(1, waitMs), ct).ConfigureAwait(false);
                continue;
            }

            if (now - next > period * MaxCatchUpTicks)
            {
                next = now;
            }

            next += period;
            if (runtime.Gate.IsPaused)
            {
                continue;
            }

            try
            {
                await StepAsync(ct).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                // Nothing a plugin does is meant to reach here, but the simulation must outlive a mistake about that:
                // a tick that throws is reported and the next one runs.
                runtime.Metrics.Fault("game loop", ex.GetType().Name + ": " + ex.Message);
            }
        }
    }

    /// <summary>Advances exactly one tick (also used by headless and smoke modes).</summary>
    public async Task<TickResult> StepAsync(CancellationToken ct = default)
    {
        // The recorded tick time covers the whole tick, including event publishing and building every player's frame,
        // not only the world step, so the operator sees what players actually wait for.
        var started = System.Diagnostics.Stopwatch.GetTimestamp();
        runtime.Bots.FlushIntents();
        var result = await runtime.World.StepAsync(ct).ConfigureAwait(false);
        Publish(result, ct);
        runtime.Players.OnTick(result);
        runtime.Metrics.RecordTick(System.Diagnostics.Stopwatch.GetElapsedTime(started));
        return result;
    }

    private void Publish(TickResult result, CancellationToken ct)
    {
        var metrics = runtime.Metrics;
        foreach (var e in result.Events)
        {
            switch (e)
            {
                case CombatResolved combat:
                    Interlocked.Increment(ref metrics.Attacks);
                    if (combat.DefenderKilled)
                    {
                        Interlocked.Increment(ref metrics.Kills);
                    }

                    var evt = new CombatResolvedEvent(
                        combat.AttackerId, combat.DefenderId, combat.DefenderKilled, combat.X, combat.Y, result.Tick);
                    runtime.Server.Subscriptions.Publish(evt, ct);
                    runtime.Index.Publish(evt, ct);
                    break;
                case DotSpawned spawned:
                    var spawn = new DotSpawnedEvent(spawned.DotId, spawned.X, spawned.Y, result.Tick);
                    runtime.Server.Subscriptions.Publish(spawn, ct);
                    break;
                case AttackRejected rejected:
                    metrics.Rejections.Record(RejectingActor(rejected.ActorId), rejected.Reason);
                    break;
                case PerkFault fault:
                    Interlocked.Increment(ref metrics.PerkFaults);
                    // Attributed to the owning plugin, so its faults share that plugin's log quota.
                    metrics.Fault((runtime.Perks.OwnerOf(fault.PerkId) ?? "host") + " perk " + fault.PerkId, fault.Message);
                    break;
            }
        }
    }

    private string RejectingActor(string actorId)
    {
        if (!runtime.World.Snapshot.TryGet(actorId, out var actor))
        {
            return RejectionCounts.ActorLabel(null, null);
        }

        var behavior = actor.Kind == DotKind.PluginBot ? runtime.Bots.BehaviorOf(actorId) : null;
        return RejectionCounts.ActorLabel(actor.Kind, behavior);
    }
}
