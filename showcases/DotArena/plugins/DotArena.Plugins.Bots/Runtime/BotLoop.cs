using DotArena.Contracts.Ipc;
using DotArena.Plugins.Bots.Behaviors;
using DotArena.Plugins.Bots.Sensing;

namespace DotArena.Plugins.Bots.Runtime;

/// <summary>
/// The bot worker's main loop at 5 Hz: sense (in the operator-selected mode), decide per behavior, submit all
/// intents in one call, and report worker-side timings. When the operator requests a comparison, the host
/// pauses the simulation and this loop runs every mode on the identical frozen world (warm-up first).
/// </summary>
internal sealed class BotLoop(IArenaWorldServer server, IArenaPluginRegistry registry, SightingBoard sightings)
{
    private const int TickMilliseconds = 200;

    private readonly Random _rng = new(1615);
    private BotAssignment[] _assignments = [];
    private BotDirective _directive = new(SensingModes.Pushdown, 0, 0, 400);
    private int _lastComparison;
    private int _tick;

    public async Task RunAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(TickMilliseconds));
        while (await timer.WaitForNextTickAsync(ct))
        {
            try
            {
                await StepAsync(ct);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                await TryLogAsync("bots: tick failed: " + ex.GetType().Name + ": " + ex.Message, ct);
            }
        }
    }

    private async Task TryLogAsync(string message, CancellationToken ct)
    {
        try
        {
            await registry.ReportLogAsync(message, ct);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // Best effort: if the connection is gone, the lifetime token ends the loop anyway.
        }
    }

    private async Task StepAsync(CancellationToken ct)
    {
        if (_tick++ % 5 == 0)
        {
            _assignments = await registry.GetBotAssignmentsAsync(ct);
            _directive = await registry.GetBotDirectiveAsync(ct);
        }

        if (_directive.ComparisonId > _lastComparison)
        {
            _lastComparison = _directive.ComparisonId;
            await CompareAsync(_directive, ct);
            _directive = await registry.GetBotDirectiveAsync(ct);
        }

        if (_assignments.Length == 0)
        {
            return;
        }

        var ids = _assignments.Select(a => a.BotId).ToArray();
        var pass = await SenseWithFallbackAsync(ids, ct);
        var behaviors = _assignments.ToDictionary(a => a.BotId, a => a.Behavior, StringComparer.Ordinal);
        var intents = new List<BotIntent>(pass.Selections.Count);
        foreach (var selection in pass.Selections)
        {
            var behavior = behaviors.GetValueOrDefault(selection.BotId, BotBrains.Coward);
            intents.Add(BotBrains.Decide(behavior, selection, selection.Power, sightings, _rng));
        }

        await server.Bots.SubmitIntentsAsync(intents);
        await registry.ReportSensingAsync(
            new SensingReport(_directive.Mode, ids.Length, 1, pass.RoundTrips, pass.ElapsedMs, pass.Selections.Count,
                BotTargeting.Checksum(pass.Selections)),
            ct);
        await StayWithinFrameLimitAsync(pass, ct);
    }

    private async Task CompareAsync(BotDirective directive, CancellationToken ct)
    {
        var ids = _assignments.Select(a => a.BotId).ToArray();
        var iterations = Math.Clamp(directive.ComparisonIterations, 1, 50);
        var reports = new List<SensingReport>(SensingModes.All.Count);
        foreach (var mode in SensingModes.All)
        {
            try
            {
                reports.Add(await MeasureAsync(mode, ids, iterations, directive.SenseRadius, ct));
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                // Report what was measured; the host marks a comparison with missing modes as failed.
                await TryLogAsync($"bots: comparison mode {SensingModes.Name(mode)} failed: {ex.Message}", ct);
            }
        }

        await registry.CompleteComparisonAsync(directive.ComparisonId, [.. reports], ct);
    }

    private async Task<SensingReport> MeasureAsync(int mode, string[] ids, int iterations, int radius, CancellationToken ct)
    {
        // Warm-up pass (JIT, plan caches, pipe buffers) is excluded from the measurement window.
        await StayWithinFrameLimitAsync(await Sensors.RunAsync(server, mode, ids, radius), ct);
        var elapsed = 0.0;
        var roundTrips = 0;
        SensingPass? last = null;
        for (var i = 0; i < iterations; i++)
        {
            last = await Sensors.RunAsync(server, mode, ids, radius);
            elapsed += last.ElapsedMs;
            roundTrips += last.RoundTrips;
            await StayWithinFrameLimitAsync(last, ct);
        }

        return new SensingReport(mode, ids.Length, iterations, roundTrips, elapsed,
            last!.Selections.Count, BotTargeting.Checksum(last.Selections));
    }

    // The host slows down a worker that sends too many frames, and its answers to pushed events then queue behind its
    // own calls. The host charges a plugin for that wait and stops one that keeps it up. Waiting until this pass's
    // calls no longer count against the limit avoids both, and keeps the limit out of the next pass's timing. A single
    // pass with more calls than the limit still waits for it, and its timing includes that wait.
    private static Task StayWithinFrameLimitAsync(SensingPass pass, CancellationToken ct)
        => Task.Delay(TimeSpan.FromSeconds(1.1 * pass.RoundTrips / PluginWorkerConnection.HostFramesPerSecond), ct);

    /// <summary>
    /// Live sensing in the operator's mode. If a pushdown call fails (e.g. a sandbox budget is exhausted), this
    /// tick falls back to the purpose-built batch endpoint instead of leaving the bots idle.
    /// </summary>
    private async Task<SensingPass> SenseWithFallbackAsync(string[] ids, CancellationToken ct)
    {
        try
        {
            return await Sensors.RunAsync(server, _directive.Mode, ids, _directive.SenseRadius);
        }
        catch (Exception ex) when (_directive.Mode == SensingModes.Pushdown && !ct.IsCancellationRequested)
        {
            await TryLogAsync("bots: pushdown failed (" + ex.Message + "); batch endpoint fallback this tick", ct);
            return await Sensors.RunAsync(server, SensingModes.BatchedRpc, ids, _directive.SenseRadius);
        }
    }
}
