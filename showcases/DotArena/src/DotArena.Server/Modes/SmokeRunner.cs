using System.Globalization;
using DotArena.Contracts.Hooks;
using DotArena.Contracts.Ipc;
using DotArena.Server.Game;
using DotArena.Server.Plugins.Lifecycle;

namespace DotArena.Server.Modes;

/// <summary>
/// End-to-end showcase check without a browser: launches both real plugin workers, plays the game in real time,
/// and verifies Call / React / Extend, sandboxed perk rules, capability denials, the mode comparison, and plugin
/// crash + restart while the game keeps running. Prints PASS lines and exits non-zero on the first failure.
/// </summary>
public static class SmokeRunner
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(45);

    public static async Task<int> RunAsync(ArenaConfig config, DotArenaOptions options)
    {
        await using var runtime = new ArenaRuntime(config with { Drifters = 60 }, options);
        using var stop = new CancellationTokenSource();
        var loop = runtime.Loop.RunAsync(stop.Token);
        try
        {
            await runtime.StartPluginsAsync();
            await Steps.RunAsync(runtime);
            Console.WriteLine("PASS: DotArena smoke complete.");
            return 0;
        }
        catch (Exception ex) when (ex is SmokeFailure or TimeoutException)
        {
            Console.Error.WriteLine("FAIL: " + ex.Message);
            var dots = runtime.World.Snapshot.Dots;
            Console.Error.WriteLine($"  state: tick {runtime.World.Snapshot.Tick}, {dots.Count} dots ({dots.Count(d => d.Kind == DotKind.PluginBot)} plugin bots), plugins: {string.Join(", ", runtime.Plugins.Select(p => p.Name + "=" + p.State))}");
            foreach (var line in runtime.Metrics.PluginLog.Snapshot().Take(15).Concat(runtime.Metrics.Faults.Snapshot().Take(10)).Concat(runtime.Metrics.Lifecycle.Snapshot().Take(15)))
            {
                Console.Error.WriteLine("  " + line);
            }

            return 1;
        }
        finally
        {
            await stop.CancelAsync();
            await loop.ContinueWith(static _ => { }, TaskScheduler.Default);
        }
    }

    private static class Steps
    {
        public static async Task RunAsync(ArenaRuntime runtime)
        {
            await Until("both plugin workers connected", () => runtime.Plugins.All(p => p.State == PluginState.Running));
            await Until("perks offered and approved", () => runtime.Perks.Active().Count >= 5);
            Pass("plugin lifecycle: workers launched, sessions established, perks approved");
            var workers = string.Join(", ", runtime.Plugins.Select(p => p.Name + (p.Isolated == true ? " sandboxed" : " plain")));
            Console.WriteLine("      worker isolation " + runtime.Isolation.Status + ": " + workers);
            if (runtime.Isolation.Supervisor is not null && runtime.Plugins.Any(p => p.Isolated != true))
            {
                throw new InvalidOperationException("the OS sandbox is available but a worker started as a plain process; see faults");
            }


            await Until("the Scanner plugin's UI panel accepted", () => runtime.Panels.Find("scanner") is not null);
            await using (var viewer = await Components.ViewerPanelSession.CreateAsync(runtime, runtime.Panels.Find("scanner")!, "p-smoke", default))
            {
                await viewer.RefreshAsync(default);
            }

            Pass("plugin UI: Scanner panel passed the host's panel limits, installed for a viewer and refreshed");

            runtime.World.Enqueue(new JoinCommand("p-smoke", "smoke", DotKind.Human, ControllerId: null));
            runtime.World.Enqueue(new LoadoutCommand("p-smoke", ["speedster", "scanner"]));
            await Until("Speedster changes speed via a sandboxed result hook",
                () => runtime.World.Snapshot.TryGet("p-smoke", out var me) && me.Speed == config(runtime).BaseSpeed * 140 / 100);
            Pass("sandboxed perk rule: Speedster +40% speed (host-side verified IR)");

            // The first fire runs the hook cold, which can miss its 5 ms wall-time budget on a busy machine (the game
            // then applies default damage to that one combat and logs a fault). Once warm it must answer.
            PerkCombatResult? armor = null;
            for (var attempt = 0; attempt < 5 && armor is not { Success: true }; attempt++)
            {
                armor = await runtime.Server.Hooks.FireAsync<PerkCombatContext, PerkCombatResult>(new PerkCombatContext("armor", false, false));
            }

            Require(armor is { Success: true, DefenderDamagePoints: -10 }, "Armor combat hook answers -10 defender damage points");
            Pass("sandboxed combat modifier: Armor halves surviving-defender damage");

            await Until("Scanner hints published through the pushed-down kernel", () => runtime.Hints.For("p-smoke", runtime.World.Snapshot.Tick).Count > 0);
            Pass("Extend/pushdown: Scanner server extension published host-computed bands");

            await Until("exact-power probes denied", () => runtime.Metrics.DenialCount >= 2);
            Pass("capabilities: sandboxed and RPC exact-power reads were both denied");

            await Until("plugin bots spawned", () => runtime.World.Snapshot.Dots.Count(d => d.Kind == DotKind.PluginBot) >= 20);
            await Until("live sensing report (pushdown)", () => runtime.Metrics.LiveSensing.ContainsKey(SensingModes.Pushdown));
            await Until("subscription sightings reach the worker", () => runtime.Metrics.Attacks > 5);
            Pass("Call + React: bots steer via typed RPC; combat events filtered host-side");

            runtime.Bots.RequestComparison();
            await Until("execution-mode comparison", () => runtime.Metrics.LastComparison?.Status.StartsWith("complete", StringComparison.Ordinal) == true,
                runtime.Bots.ComparisonTime);
            var comparison = runtime.Metrics.LastComparison!;
            Require(comparison.Status.Contains("identical", StringComparison.Ordinal) && comparison.Reports.Count == SensingModes.All.Count, comparison.Status);
            foreach (var r in comparison.Reports)
            {
                Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"      {SensingModes.Name(r.Mode),-28} {r.ElapsedMs / r.Iterations,8:0.00} ms/pass  {r.RoundTrips / r.Iterations,6} round trips/pass  ({r.Bots} bots)"));
            }

            Pass("comparison: the simple API, pushdown and the batch endpoint produced identical selections");

            var bots = runtime.Plugin("bots")!;
            Require(bots.State == PluginState.Running && bots.ProcessId is not null,
                "bots plugin still running after the comparison (state " + bots.State + ", process " + bots.ProcessId + ")");
            await bots.StopAsync(kill: true);
            await Until("killed bot worker cleaned up", () => bots.State == PluginState.Crashed &&
                runtime.World.Snapshot.Dots.All(d => d.Kind != DotKind.PluginBot));
            Require(runtime.Perks.IsActive("armor"), "perks plugin unaffected by bots crash");
            var tick = runtime.World.Snapshot.Tick;
            await Until("game keeps ticking", () => runtime.World.Snapshot.Tick > tick + 10);
            await bots.StartAsync();
            await Until("restarted bot worker", () => bots.State == PluginState.Running &&
                runtime.World.Snapshot.Dots.Count(d => d.Kind == DotKind.PluginBot) >= 20);
            Pass("lifecycle: bot worker killed (bots withdrawn, game kept running) and restarted");

            var perks = runtime.Plugin("perks")!;
            await perks.StopAsync();
            await Until("perks withdrawn after graceful stop", () => perks.State == PluginState.Stopped && !runtime.Perks.IsActive("speedster") &&
                runtime.World.Snapshot.TryGet("p-smoke", out var me) && me.Speed == config(runtime).BaseSpeed);
            Pass("lifecycle: graceful stop (state Stopped) reverts every modifier on the next refresh");
        }

        private static ArenaConfig config(ArenaRuntime runtime) => runtime.World.Config;
    }

    private static async Task Until(string what, Func<bool> condition, TimeSpan extra = default)
    {
        var deadline = DateTime.UtcNow + Timeout + extra;
        while (!condition())
        {
            if (DateTime.UtcNow > deadline)
            {
                throw new TimeoutException("timed out waiting for: " + what);
            }

            await Task.Delay(50);
        }
    }

    private static void Require(bool condition, string what)
    {
        if (!condition)
        {
            throw new SmokeFailure(what);
        }
    }

    private static void Pass(string what) => Console.WriteLine("PASS: " + what);

    private sealed class SmokeFailure(string message) : Exception(message);
}
