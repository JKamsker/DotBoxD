using DotArena.Engine.Rules;

namespace DotArena.Server.Game;

/// <summary>
/// Host-computed Scanner hints, per observer. Bands are computed here, from hidden power, and only ever leave
/// the host inside the observing player's own client frame (or that player's UI panel). Plugins can ask for a
/// hint to be published but never read one back.
/// </summary>
public sealed class ScanHints
{
    public const string ScannerPerk = "scanner";
    public const int ScanRadius = 500;
    private const int HintLifetimeTicks = 40;

    private readonly object _gate = new();
    private readonly Dictionary<string, Dictionary<string, (int Band, int ExpiresTick)>> _byObserver = new(StringComparer.Ordinal);

    /// <summary>
    /// Publishes the band of <paramref name="targetId"/> to <paramref name="observerId"/> if the observer is alive,
    /// has Scanner equipped (and Scanner is active), and the target is a living dot within scan radius.
    /// </summary>
    public bool Reveal(ArenaSnapshot snapshot, string observerId, string targetId, Func<string, bool> perkActive)
    {
        if (!snapshot.TryGet(observerId, out var observer) || !observer.Alive ||
            !observer.Loadout.Contains(ScannerPerk, StringComparer.Ordinal) || !perkActive(ScannerPerk) ||
            !snapshot.TryGet(targetId, out var target) || !target.Alive ||
            string.Equals(observerId, targetId, StringComparison.Ordinal) ||
            ArenaSnapshot.DistSq(observer.X, observer.Y, target.X, target.Y) > (long)ScanRadius * ScanRadius)
        {
            return false;
        }

        var band = StrengthBands.Compare(observer.Power, target.Power);
        lock (_gate)
        {
            if (!_byObserver.TryGetValue(observerId, out var hints))
            {
                hints = new Dictionary<string, (int, int)>(StringComparer.Ordinal);
                _byObserver[observerId] = hints;
            }

            if (hints.Count >= 64 && !hints.ContainsKey(targetId))
            {
                return false;
            }

            hints[targetId] = (band, snapshot.Tick + HintLifetimeTicks);
        }

        return true;
    }

    /// <summary>Unexpired hints for one observer.</summary>
    public IReadOnlyList<(string TargetId, int Band)> For(string observerId, int tick)
    {
        lock (_gate)
        {
            if (!_byObserver.TryGetValue(observerId, out var hints))
            {
                return [];
            }

            foreach (var expired in hints.Where(h => h.Value.ExpiresTick < tick).Select(h => h.Key).ToArray())
            {
                hints.Remove(expired);
            }

            return [.. hints.Select(h => (h.Key, h.Value.Band))];
        }
    }

    public (int Weaker, int Similar, int Stronger) Summary(string observerId, int tick)
    {
        var hints = For(observerId, tick);
        return (
            hints.Count(h => h.Band == StrengthBands.Weaker),
            hints.Count(h => h.Band == StrengthBands.Similar),
            hints.Count(h => h.Band == StrengthBands.Stronger));
    }

    public void Forget(string observerId)
    {
        lock (_gate)
        {
            _byObserver.Remove(observerId);
        }
    }
}
