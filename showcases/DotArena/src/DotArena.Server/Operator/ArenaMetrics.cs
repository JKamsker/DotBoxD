using System.Collections.Concurrent;
using DotArena.Contracts.Ipc;

namespace DotArena.Server.Operator;

/// <summary>
/// Real host-side measurements for the operator panel. Everything here is counted or timed where it happens;
/// nothing is estimated. Worker-side timings arrive separately as <see cref="SensingReport"/>s and are labelled
/// as such. Readers take snapshots on their own cadence, decoupled from the game tick.
/// </summary>
public sealed class ArenaMetrics
{
    private readonly object _tickGate = new();
    private readonly double[] _tickMs = new double[2048];
    private readonly long[] _tickAt = new long[2048];
    private int _tickCount;

    public ConcurrentDictionary<string, PluginCounters> Plugins { get; } = new(StringComparer.Ordinal);

    public BoundedLog Denials { get; } = new(40);
    public BoundedLog Faults { get; } = new(40);
    public BoundedLog Lifecycle { get; } = new(60);
    public BoundedLog PluginLog { get; } = new(80);

    public long Attacks;
    public long Kills;
    public RejectionCounts Rejections { get; } = new();
    public long PerkStatCalls;
    public long PerkCombatCalls;
    public long PerkHookTicks;
    public long PerkFaults;
    public long PerkBudgetDeferrals;
    public long DenialCount;
    public long BudgetFaults;
    public long SubscriptionDeliveries;
    public long ClientFrames;
    public long ClientBytes;

    public ConcurrentDictionary<int, (SensingReport Report, DateTimeOffset At)> LiveSensing { get; } = new();

    public ComparisonResult? LastComparison { get; set; }

    public PluginCounters For(string plugin) => Plugins.GetOrAdd(plugin, static name => new PluginCounters(name));

    public void RecordTick(TimeSpan duration)
    {
        lock (_tickGate)
        {
            var slot = _tickCount++ % _tickMs.Length;
            _tickMs[slot] = duration.TotalMilliseconds;
            _tickAt[slot] = Environment.TickCount64;
        }
    }

    /// <summary>Tick statistics over the last <paramref name="window"/>: count, rate, mean, p95, p99, max (ms).</summary>
    public TickStats Ticks(TimeSpan window)
    {
        var cutoff = Environment.TickCount64 - (long)window.TotalMilliseconds;
        var samples = new List<double>();
        lock (_tickGate)
        {
            var available = Math.Min(_tickCount, _tickMs.Length);
            for (var i = 0; i < available; i++)
            {
                if (_tickAt[i] >= cutoff)
                {
                    samples.Add(_tickMs[i]);
                }
            }
        }

        if (samples.Count == 0)
        {
            return new TickStats(0, 0, 0, 0, 0, 0);
        }

        samples.Sort();
        return new TickStats(
            samples.Count,
            samples.Count / window.TotalSeconds,
            samples.Average(),
            Percentile(samples, 0.95),
            Percentile(samples, 0.99),
            samples[^1]);
    }

    public void Deny(string plugin, string operation, string message)
    {
        Interlocked.Increment(ref DenialCount);
        if (Plugins.TryGetValue(plugin, out var counters))
        {
            Interlocked.Increment(ref counters.Denials);
        }

        Denials.Add($"{plugin}: {Trim(operation)}: {Trim(message)}");
    }

    public void Fault(string source, string message)
    {
        Faults.Add($"{Trim(source)}: {Trim(message)}");
        if (message.Contains("fuel", StringComparison.OrdinalIgnoreCase) ||
            message.Contains("budget", StringComparison.OrdinalIgnoreCase) ||
            message.Contains("host call", StringComparison.OrdinalIgnoreCase))
        {
            Interlocked.Increment(ref BudgetFaults);
        }
    }

    /// <summary>
    /// The first line of <paramref name="message"/>, cut to 240 characters without copying the rest, with control
    /// characters replaced (see <see cref="PlainText"/>) so it is safe to print.
    /// </summary>
    public static string Trim(string message)
    {
        var line = (message ?? string.Empty).AsSpan();
        var newline = line.IndexOf('\n');
        line = (newline >= 0 ? line[..newline] : line).Trim();
        return line.Length <= 240 ? PlainText.Clean(line) : PlainText.Clean(line[..240]) + "…";
    }

    private static double Percentile(List<double> sorted, double p)
        => sorted[Math.Clamp((int)Math.Ceiling(p * sorted.Count) - 1, 0, sorted.Count - 1)];
}

public readonly record struct TickStats(int Samples, double Rate, double MeanMs, double P95Ms, double P99Ms, double MaxMs);

public sealed record ComparisonResult(int Id, string Status, int Entities, IReadOnlyList<SensingReport> Reports, DateTimeOffset At);

/// <summary>Per-plugin IPC and execution counters.</summary>
public sealed class PluginCounters(string name)
{
    public string Name { get; } = name;

    public long FramesIn;
    public long FramesOut;

    /// <summary>Time the host spent waiting before reading on, because the worker sent faster than its budget.</summary>
    public long ThrottledTicks;
    public long BytesIn;
    public long BytesOut;
    public long ExtensionCalls;
    public long ExtensionArgBytes;
    public long ExtensionResultBytes;
    public long ExtensionHostTicks;
    public long InstalledKernels;

    /// <summary>Host time spent serving this plugin's direct world calls (Stopwatch ticks).</summary>
    public long HostCallTicks;

    /// <summary>Calls the host refused or that failed; the cost guard counts them as failed runs.</summary>
    public long Denials;

    public ConcurrentDictionary<string, long> RpcCalls { get; } = new(StringComparer.Ordinal);

    public void Rpc(string method) => RpcCalls.AddOrUpdate(method, 1, static (_, v) => v + 1);
}

/// <summary>
/// A small thread-safe log of timestamped lines, kept per source. A line's source is the first word before its first
/// ':' or space (a plugin name, or a fixed host prefix). Each source keeps its own newest
/// <see cref="LinesPerSource"/> lines and may add <see cref="LinesPerSecondPerSource"/> per second, so one noisy
/// plugin can neither hold much memory nor push other plugins' or the host's lines out. Lines are cut to
/// <see cref="MaxLineLength"/> characters; <see cref="Suppressed"/> counts what the rate limit dropped.
/// </summary>
public sealed class BoundedLog(int capacity)
{
    public const int MaxLineLength = 300;
    public const int LinesPerSecondPerSource = 10;
    private const int MaxSources = 32;

    private readonly object _gate = new();
    private readonly Dictionary<string, Source> _sources = new(StringComparer.Ordinal);
    private long _sequence;
    private long _suppressed;

    /// <summary>Newest lines each source keeps.</summary>
    public int LinesPerSource { get; } = Math.Max(5, capacity / 4);

    public long Suppressed => Interlocked.Read(ref _suppressed);

    public void Add(string line)
    {
        line ??= string.Empty;
        line = line.Length > MaxLineLength ? PlainText.Clean(line.AsSpan(0, MaxLineLength)) + "…" : PlainText.Clean(line);

        lock (_gate)
        {
            var source = SourceOf(line);
            if (!source.Budget.TryTake())
            {
                Interlocked.Increment(ref _suppressed);
                return;
            }

            var stamp = DateTimeOffset.Now.ToString("HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture);
            source.Lines.Enqueue((++_sequence, stamp + "  " + line));
            while (source.Lines.Count > LinesPerSource)
            {
                source.Lines.Dequeue();
            }
        }
    }

    /// <summary>Every source's kept lines, newest first.</summary>
    public string[] Snapshot()
    {
        lock (_gate)
        {
            return [.. _sources.Values.SelectMany(s => s.Lines).OrderByDescending(l => l.Sequence).Select(l => l.Text)];
        }
    }

    public bool Any(Func<string, bool> predicate)
    {
        lock (_gate)
        {
            return _sources.Values.Any(s => s.Lines.Any(l => predicate(l.Text)));
        }
    }

    // Callers hold _gate. Past MaxSources, new sources share one overflow source.
    private Source SourceOf(string line)
    {
        var end = line.AsSpan().IndexOfAny(':', ' ');
        var key = end is > 0 and <= 48 ? line[..end] : string.Empty;
        if (!_sources.TryGetValue(key, out var source))
        {
            key = _sources.Count < MaxSources ? key : "*";
            if (!_sources.TryGetValue(key, out source))
            {
                source = new Source();
                _sources[key] = source;
            }
        }

        return source;
    }

    private sealed class Source
    {
        public RateBudget Budget { get; } = new(LinesPerSecondPerSource);

        public Queue<(long Sequence, string Text)> Lines { get; } = new();
    }
}

/// <summary>
/// Allows at most <paramref name="perSecond"/> events per one-second window and counts the rest. Used for
/// plugin-driven log lines, so a chatty or hostile plugin cannot flood the host console or the operator log.
/// </summary>
public sealed class RateBudget(int perSecond)
{
    private readonly object _gate = new();
    private long _window;
    private int _used;

    public long Dropped { get; private set; }

    public bool TryTake()
    {
        var window = Environment.TickCount64 / 1000;
        lock (_gate)
        {
            if (window != _window)
            {
                _window = window;
                _used = 0;
            }

            if (_used < perSecond)
            {
                _used++;
                return true;
            }

            Dropped++;
            return false;
        }
    }
}
