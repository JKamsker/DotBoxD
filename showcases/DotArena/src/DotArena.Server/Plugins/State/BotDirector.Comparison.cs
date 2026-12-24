using DotArena.Contracts.Ipc;
using DotArena.Server.Operator;

namespace DotArena.Server.Plugins.State;

/// <summary>The execution-mode comparison: the world stands still while the bot plugin runs every sensing mode on it.</summary>
public sealed partial class BotDirector
{
    private const string ComparisonPause = "execution-mode comparison";

    // Round trips every mode together waits for in one pass (3 + 2 + 1 + 1), and some to spare.
    private const int WaitsPerPass = 10;

    private int _comparisonId;
    private int _pendingComparison;

    public int ComparisonIterations { get; set; } = 10;

    /// <summary>Simulated ping of the plugin workers; a comparison gets more time when each round trip takes longer.</summary>
    public TimeSpan WorkerPing { get; init; }

    /// <summary>How long a comparison may take, and so how long it can keep the world paused.</summary>
    public TimeSpan ComparisonTime => TimeSpan.FromSeconds(30) + (WorkerPing * WaitsPerPass * (ComparisonIterations + 1));

    /// <summary>Freezes the world and asks the bot plugin to run every sensing mode on it.</summary>
    public int RequestComparison()
    {
        lock (_gate)
        {
            gate.Pause(ComparisonPause, ComparisonTime);
            var id = Interlocked.Increment(ref _comparisonId);
            Volatile.Write(ref _pendingComparison, id);
            metrics.LastComparison = new ComparisonResult(id, "running", world.Snapshot.Dots.Count, [], DateTimeOffset.Now);
            return id;
        }
    }

    public void CompleteComparison(string owner, int id, IReadOnlyList<SensingReport> results)
    {
        lock (_gate)
        {
            // Only a plugin that drives bots can finish (and so un-pause) a comparison, and only once.
            if (id == 0 || id != Volatile.Read(ref _pendingComparison) || !_behaviorOwners.ContainsValue(owner))
            {
                return;
            }

            // Late results were partly measured on a moving world.
            if (FailExpiredComparisonLocked(id))
            {
                return;
            }

            Volatile.Write(ref _pendingComparison, 0);
        }

        var reports = results.Where(r => r is not null).Take(8).ToArray();
        var equal = reports.Select(r => (r.Checksum, r.Selections)).Distinct().Count() == 1;
        var status = reports.Length < SensingModes.All.Count
            ? $"failed: only {reports.Length} of {SensingModes.All.Count} modes completed (see plugin log and faults)"
            : equal ? "complete: all modes produced identical selections" : "complete: OUTPUTS DIFFER";
        metrics.LastComparison = new ComparisonResult(id, status, world.Snapshot.Dots.Count, reports, DateTimeOffset.Now);
        metrics.PluginLog.Add($"{owner}: comparison #{id} {status}");
        // An operator pause (or any other reason) is not the plugin's to lift.
        gate.Resume(ComparisonPause);
    }

    /// <summary>
    /// True while a comparison this plugin can answer is pending: the cost guard lets that plugin exceed its sandbox
    /// budget for the duration, because it runs every sensing mode back to back on purpose.
    /// </summary>
    public bool IsComparing(string owner)
    {
        lock (_gate)
        {
            var pending = Volatile.Read(ref _pendingComparison);
            if (pending == 0)
            {
                return false;
            }

            return !FailExpiredComparisonLocked(pending) && _behaviorOwners.ContainsValue(owner);
        }
    }

    // A comparison lasts only as long as its own pause. Once that has expired (or another pause replaced it), an
    // unanswered comparison is over: it must not excuse the plugin during a later pause.
    private bool FailExpiredComparisonLocked(int id)
    {
        if (gate.IsPaused && string.Equals(gate.Reason, ComparisonPause, StringComparison.Ordinal))
        {
            return false;
        }

        Volatile.Write(ref _pendingComparison, 0);
        metrics.LastComparison = new ComparisonResult(
            id, "failed: the bot plugin did not answer in time", world.Snapshot.Dots.Count, [], DateTimeOffset.Now);
        return true;
    }
}
