using System.Diagnostics;
using System.Globalization;

namespace DotArena.Server.Modes;

/// <summary>
/// Engine-only stress scenarios: seeded drifter populations stepped back to back (no sleeping), after a warm-up.
/// Reports host tick duration (mean / p95 / p99 / max) and the tick rate the host could sustain. No plugins and
/// no networking are involved, so this measures the simulation itself.
/// <code>dotnet run --project showcases/DotArena/src/DotArena.Server -c Release -- --headless --entities 100,1000,5000 --ticks 600</code>
/// </summary>
public static class HeadlessRunner
{
    public static async Task<int> RunAsync(ArenaConfig baseConfig, IConfiguration configuration)
    {
        var ticks = configuration.GetValue("ticks", 600);
        var warmup = configuration.GetValue("warmup", 100);
        var counts = (configuration["entities"] ?? "100,1000,5000")
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(c => int.Parse(c, CultureInfo.InvariantCulture))
            .ToArray();

        Console.WriteLine($"DotArena headless stress | seed {baseConfig.Seed} | {ticks} measured ticks after {warmup} warm-up | {Environment.ProcessorCount} logical CPUs | .NET {Environment.Version}");
        Console.WriteLine("entities | mean ms | p95 ms | p99 ms | max ms | sustainable ticks/s | attacks");
        foreach (var count in counts)
        {
            var world = new ArenaWorld(baseConfig with { Drifters = count });
            for (var i = 0; i < warmup; i++)
            {
                await world.StepAsync();
            }

            var samples = new double[ticks];
            var attacks = 0;
            for (var i = 0; i < ticks; i++)
            {
                var started = Stopwatch.GetTimestamp();
                var result = await world.StepAsync();
                samples[i] = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
                attacks += result.Events.Count(e => e is CombatResolved);
            }

            Array.Sort(samples);
            var mean = samples.Average();
            Console.WriteLine(string.Create(
                CultureInfo.InvariantCulture,
                $"{count,8} | {mean,7:0.000} | {P(samples, 0.95),6:0.000} | {P(samples, 0.99),6:0.000} | {samples[^1],6:0.000} | {1000 / mean,19:0} | {attacks}"));
        }

        return 0;
    }

    private static double P(double[] sorted, double p)
        => sorted[Math.Clamp((int)Math.Ceiling(p * sorted.Length) - 1, 0, sorted.Length - 1)];
}
