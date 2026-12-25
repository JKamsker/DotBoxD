using System.Diagnostics;

namespace DotArena.Server.Plugins.Lifecycle;

/// <summary>
/// Paces how fast the host reads one worker's diagnostic stream. Past the per-window budget the reader waits for the
/// next window, so the worker blocks on its own full pipe and the host's parsing cost stays bounded. A stream that is
/// over budget for several windows in a row is a flood, and the worker is stopped.
/// </summary>
internal sealed class OutputPacer(int charsPerWindow, TimeSpan window, int maxFloodedWindows)
{
    private long _windowStart = Stopwatch.GetTimestamp();
    private int _taken;
    private bool _over;
    private int _floodedWindows;

    /// <summary>32 K characters per second; five seconds in a row over that is a flood.</summary>
    public static OutputPacer ForWorker() => new(32 * 1024, TimeSpan.FromSeconds(1), 5);

    /// <summary>A description of the budget for logs.</summary>
    public string Describe()
        => $"stderr over {charsPerWindow / 1024} K characters per {window.TotalSeconds:0.##} s for {maxFloodedWindows} windows in a row";

    /// <summary>
    /// Accounts for <paramref name="chars"/> just read, waiting out the window when it is over budget. Returns
    /// <see langword="false"/> once the stream has been over budget for too many windows in a row.
    /// </summary>
    public async ValueTask<bool> TakeAsync(int chars)
    {
        Roll();
        _taken += chars;
        if (_taken <= charsPerWindow)
        {
            return true;
        }

        _over = true;
        // Task.Delay drops fractions of a millisecond. Returning that early would let a flood through until the window ends.
        while (window - Stopwatch.GetElapsedTime(_windowStart) is var remaining && remaining > TimeSpan.Zero)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(Math.Ceiling(remaining.TotalMilliseconds))).ConfigureAwait(false);
        }

        Roll();
        return _floodedWindows < maxFloodedWindows;
    }

    private void Roll()
    {
        var elapsed = Stopwatch.GetElapsedTime(_windowStart);
        if (elapsed < window)
        {
            return;
        }

        // Only back-to-back over-budget windows count; a quiet window in between starts the count again.
        _floodedWindows = _over && elapsed < window * 2 ? _floodedWindows + 1 : 0;
        _windowStart = Stopwatch.GetTimestamp();
        _taken = 0;
        _over = false;
    }
}
