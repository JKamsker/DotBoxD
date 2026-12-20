using System.Collections.Concurrent;

namespace DotArena.Server.Operator;

/// <summary>
/// Rejected attack requests, counted by who sent them and why the world refused them. The actor is a coarse label
/// (see <see cref="ActorLabel"/>), never a player name, so the operator sees which kind of dot causes rejections
/// and the set of rows stays small.
/// </summary>
public sealed class RejectionCounts
{
    private static readonly AttackRejection[] Reasons = Enum.GetValues<AttackRejection>();
    private readonly ConcurrentDictionary<string, long[]> _byActor = new(StringComparer.Ordinal);
    private long _total;

    public long Total => Interlocked.Read(ref _total);

    public void Record(string actor, AttackRejection reason)
    {
        var index = Array.IndexOf(Reasons, reason);
        if (index < 0)
        {
            return;
        }

        var row = _byActor.GetOrAdd(actor, static _ => new long[Reasons.Length]);
        Interlocked.Increment(ref row[index]);
        Interlocked.Increment(ref _total);
    }

    /// <summary>
    /// The reasons that occurred at least once (the table's columns) and one row per actor, with counts in column
    /// order. Rows are sorted by total, largest first.
    /// </summary>
    public RejectionTable Snapshot()
    {
        var rows = _byActor
            .Select(a => (Actor: a.Key, Counts: ReadAll(a.Value)))
            .ToList();
        var used = Enumerable.Range(0, Reasons.Length).Where(i => rows.Any(r => r.Counts[i] > 0)).ToArray();
        return new RejectionTable(
            Total,
            [.. used.Select(i => Reasons[i].ToString())],
            [.. rows
                .Select(r => new RejectionRow(r.Actor, r.Counts.Sum(), [.. used.Select(i => r.Counts[i])]))
                .OrderByDescending(r => r.Total)
                .ThenBy(r => r.Actor, StringComparer.Ordinal)]);
    }

    private static long[] ReadAll(long[] row)
    {
        var copy = new long[row.Length];
        for (var i = 0; i < row.Length; i++)
        {
            copy[i] = Interlocked.Read(ref row[i]);
        }

        return copy;
    }

    /// <summary>
    /// "human", "drifter", "bot: &lt;behavior&gt;" (or "bot" once its behavior is gone), or "unknown" for an actor
    /// that is not in the world.
    /// </summary>
    public static string ActorLabel(DotKind? kind, string? behavior) => kind switch
    {
        DotKind.Human => "human",
        DotKind.Drifter => "drifter",
        DotKind.PluginBot => behavior is null ? "bot" : "bot: " + behavior,
        _ => "unknown"
    };
}

public sealed record RejectionTable(long Total, IReadOnlyList<string> Reasons, IReadOnlyList<RejectionRow> ByActor);

public sealed record RejectionRow(string Actor, long Total, IReadOnlyList<long> Counts);
