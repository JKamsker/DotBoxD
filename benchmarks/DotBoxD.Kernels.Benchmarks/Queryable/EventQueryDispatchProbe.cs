using System.Diagnostics;
using DotBoxD.Queryable.Authoring;

namespace DotBoxD.Kernels.Benchmarks.Queryable;

internal static class EventQueryDispatchProbe
{
    private const int Warmup = 20_000;
    private const int Iterations = 1_000_000;

    public static void Run()
    {
        var broad = Scenario.Broad();
        var indexedHit = Scenario.IndexedHit();
        var indexedMiss = Scenario.IndexedMiss();

        _ = Measure(broad, Warmup);
        _ = Measure(indexedHit, Warmup);
        _ = Measure(indexedMiss, Warmup);

        Console.WriteLine("Event query dispatch probe");
        Write("Broad single subscriber", Measure(broad, Iterations));
        Write("Indexed hit", Measure(indexedHit, Iterations));
        Write("Indexed miss", Measure(indexedMiss, Iterations));
        WritePopulated("10,000 keys, hit", Scenario.Keys(10_000, "player-5000"), Iterations);
        WritePopulated("10,000 keys, miss", Scenario.Keys(10_000, "nobody"), Iterations);
        WritePopulated("10 keys, hit", Scenario.Keys(10, "player-5"), Iterations);
        WritePopulated("Broad x10", Scenario.Broad(10), Iterations / 10);
        WritePopulated("Broad x1,000", Scenario.Broad(1_000), Iterations / 200);
        WritePopulated("One bucket x1,000", Scenario.Bucket(1_000), Iterations / 200);
        WritePopulated("Broad x1,000 thinned", Scenario.ThinnedBroad(1_000), Iterations / 200);
        WritePopulated("10,000 keys, varied miss", Scenario.VariedKeys(10_000, hit: false), Iterations);
        // Few enough publishes that no filter reaches its compilation threshold, which would dominate.
        WritePopulated("50,000 keys, varied hit", Scenario.VariedKeys(50_000, hit: true), Iterations / 20);
        WritePopulated("50,000 keys, varied miss", Scenario.VariedKeys(50_000, hit: false), Iterations);
    }

    private static void WritePopulated(string name, Scenario scenario, int iterations)
    {
        _ = Measure(scenario, Math.Min(Warmup, iterations));
        Write(name, Measure(scenario, iterations));
    }

    private static Measurement Measure(Scenario scenario, int iterations)
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        var allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
        var watch = Stopwatch.StartNew();
        for (var i = 0; i < iterations; i++)
        {
            scenario.Publish();
        }

        watch.Stop();
        return new Measurement(watch.Elapsed, GC.GetAllocatedBytesForCurrentThread() - allocatedBefore, iterations);
    }

    private static void Write(string name, Measurement measurement)
    {
        Console.WriteLine(
            $"{name,-24} {measurement.Elapsed.TotalMilliseconds,8:N1} ms " +
            $"{measurement.Elapsed.TotalNanoseconds / measurement.Iterations,8:N1} ns/op " +
            $"{measurement.Allocated,12:N0} B " +
            $"{(double)measurement.Allocated / measurement.Iterations,8:N1} B/op");
    }

    private sealed class Scenario
    {
        private readonly EventQueryHost _host = new();
        private readonly HookContext _context = new(new InMemoryPluginMessageSink(), CancellationToken.None);
        private readonly AttackEvent[] _events;
        private int _next;
        private int _dispatches;

        private Scenario(params AttackEvent[] events)
        {
            _events = events;
        }

        public static Scenario Broad()
        {
            var scenario = new Scenario(new AttackEvent("player-1", "target", 8));
            scenario._host.Query<AttackEvent>()
                .SubscribeAsync((_, _) =>
                {
                    scenario._dispatches++;
                    return ValueTask.CompletedTask;
                })
                .GetAwaiter()
                .GetResult();
            return scenario;
        }

        public static Scenario IndexedHit()
        {
            var scenario = new Scenario(new AttackEvent("player-1", "target", 8));
            scenario._host.Query<AttackEvent>()
                .Where(e => e.AttackerId == "player-1")
                .SubscribeAsync((_, _) =>
                {
                    scenario._dispatches++;
                    return ValueTask.CompletedTask;
                })
                .GetAwaiter()
                .GetResult();
            return scenario;
        }

        public static Scenario IndexedMiss()
        {
            var scenario = new Scenario(new AttackEvent("player-2", "target", 8));
            scenario._host.Query<AttackEvent>()
                .Where(e => e.AttackerId == "player-1")
                .SubscribeAsync((_, _) =>
                {
                    scenario._dispatches++;
                    return ValueTask.CompletedTask;
                })
                .GetAwaiter()
                .GetResult();
            return scenario;
        }

        public static Scenario Keys(int count, string attacker)
        {
            var scenario = new Scenario(new AttackEvent(attacker, "target", 8));
            for (var i = 0; i < count; i++)
            {
                var key = $"player-{i}";
                scenario.Add(scenario._host.Query<AttackEvent>().Where(e => e.AttackerId == key));
            }

            return scenario;
        }

        public static Scenario Broad(int count)
        {
            var scenario = new Scenario(new AttackEvent("player-1", "target", 8));
            for (var i = 0; i < count; i++)
            {
                scenario.Add(scenario._host.Query<AttackEvent>());
            }

            return scenario;
        }

        // Leaves every 32nd of a larger set, spread evenly over the registration order.
        public static Scenario ThinnedBroad(int count)
        {
            var scenario = new Scenario(new AttackEvent("player-1", "target", 8));
            var handles = Enumerable.Range(0, count * 32)
                .Select(_ => scenario.Add(scenario._host.Query<AttackEvent>()))
                .ToArray();
            for (var i = 0; i < handles.Length; i++)
            {
                if (i % 32 != 0)
                {
                    handles[i].Dispose();
                }
            }

            return scenario;
        }

        // Publishes a different key each time, so that lookups do not stay in the CPU cache.
        public static Scenario VariedKeys(int count, bool hit)
        {
            var keys = Enumerable.Range(0, count).Select(i => $"player-{i}").ToArray();
            var random = new Random(1458);
            var scenario = new Scenario(Enumerable.Range(0, 1 << 16)
                .Select(_ => new AttackEvent($"{(hit ? "player" : "nobody")}-{random.Next(count)}", "target", 8))
                .ToArray());
            foreach (var key in keys)
            {
                scenario.Add(scenario._host.Query<AttackEvent>().Where(e => e.AttackerId == key));
            }

            return scenario;
        }

        public static Scenario Bucket(int count)
        {
            var scenario = new Scenario(new AttackEvent("player-1", "target", 8));
            for (var i = 0; i < count; i++)
            {
                scenario.Add(scenario._host.Query<AttackEvent>().Where(e => e.AttackerId == "player-1"));
            }

            return scenario;
        }

        private EventQuerySubscriptionHandle Add(EventQuery<AttackEvent> query)
        {
            return query.SubscribeAsync((_, _) =>
            {
                _dispatches++;
                return ValueTask.CompletedTask;
            }).GetAwaiter().GetResult();
        }

        public void Publish()
        {
            _host.PublishAsync(_events[_next++ % _events.Length], _context).GetAwaiter().GetResult();
        }
    }

    private readonly record struct Measurement(TimeSpan Elapsed, long Allocated, int Iterations);

    private readonly record struct AttackEvent(string AttackerId, string TargetId, int Damage);
}
