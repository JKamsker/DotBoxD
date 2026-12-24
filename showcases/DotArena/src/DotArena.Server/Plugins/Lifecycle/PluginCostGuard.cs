using System.Globalization;
using DotArena.Server.Plugins.Hosting;

namespace DotArena.Server.Plugins.Lifecycle;

/// <summary>
/// Attributes host cost to one plugin and decides when it has used more than its share. Each sample compares the
/// plugin's cumulative usage (sandbox time and failed runs of its kernels, plus host time of its installs and direct
/// world calls) with the previous sample. Two rules stop a plugin:
/// <list type="bullet">
///   <item>a burst: <see cref="ArenaLimits.CostStrikes"/> samples in a row over the per-second time or failure budget;</item>
///   <item>sustained use: more than <see cref="ArenaLimits.SandboxTimePerWindow"/> over the last
///   <see cref="ArenaLimits.CostWindow"/> samples, so pausing a second between bursts does not reset anything.</item>
/// </list>
/// Per-run budgets already bound each single call; this bounds what a plugin can do by calling often.
/// </summary>
public sealed class PluginCostGuard(ArenaLimits limits)
{
    private readonly Queue<TimeSpan> _window = new();
    private TimeSpan _windowTotal;
    private TimeSpan _lastTime;
    private long _lastFailures;
    private int _strikes;

    public int Strikes => _strikes;

    /// <summary>
    /// Records one sample taken <paramref name="interval"/> after the previous one. Returns the reason to stop the
    /// plugin, or <see langword="null"/> while it stays within budget. An <paramref name="exempt"/> sample (an
    /// operator-requested benchmark) only advances the baseline.
    /// </summary>
    public string? Observe(TimeSpan totalTime, long totalFailures, TimeSpan interval, bool exempt = false)
    {
        var time = totalTime - _lastTime;
        var failures = totalFailures - _lastFailures;
        _lastTime = totalTime;
        _lastFailures = totalFailures;
        Slide(exempt ? TimeSpan.Zero : time);
        if (exempt)
        {
            return null;
        }

        var seconds = Math.Max(interval.TotalSeconds, 0.001);
        var over = time > limits.SandboxTimePerSecond * seconds || failures > limits.MaxFailuresPerSecond * seconds;
        _strikes = over ? _strikes + 1 : 0;
        if (_strikes >= limits.CostStrikes)
        {
            return string.Create(
                CultureInfo.InvariantCulture,
                $"over its sandbox budget for {_strikes} samples in a row (last: {time.TotalMilliseconds:0} ms of sandbox time, {failures} failed runs in {seconds:0.#} s)");
        }

        return _windowTotal > limits.SandboxTimePerWindow
            ? string.Create(
                CultureInfo.InvariantCulture,
                $"used {_windowTotal.TotalMilliseconds:0} ms of host time in the last {_window.Count} samples (limit {limits.SandboxTimePerWindow.TotalMilliseconds:0} ms)")
            : null;
    }

    private void Slide(TimeSpan time)
    {
        _window.Enqueue(time);
        _windowTotal += time;
        while (_window.Count > Math.Max(1, limits.CostWindow))
        {
            _windowTotal -= _window.Dequeue();
        }
    }
}
