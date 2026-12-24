using DotArena.Plugins.Bots.Sensing;

namespace DotArena.Plugins.Bots.Behaviors;

/// <summary>
/// Recent "this dot just survived a fight here" sightings, fed by a host-filtered subscription
/// (see <see cref="Runtime.Reactions"/>). The filter runs host-side; only matching combat events cross the process boundary.
/// </summary>
public sealed class SightingBoard
{
    private const long FreshMilliseconds = 3000;

    private readonly object _gate = new();
    private readonly Dictionary<string, (WeakenedSighting Sighting, long At)> _recent = new(StringComparer.Ordinal);
    private int _received;

    public int Received => Volatile.Read(ref _received);

    public void Observe(WeakenedSighting sighting)
    {
        lock (_gate)
        {
            _received++;
            _recent[sighting.DotId] = (sighting, Environment.TickCount64);
        }
    }

    /// <summary>
    /// The fresh sighting closest to (<paramref name="x"/>, <paramref name="y"/>) within
    /// <paramref name="maxDistance"/>, skipping <paramref name="excludeId"/>: a bot that survived a fight is sighted
    /// too, and must not pounce on itself.
    /// </summary>
    public WeakenedSighting? Closest(int x, int y, int maxDistance, string? excludeId = null)
    {
        lock (_gate)
        {
            var now = Environment.TickCount64;
            WeakenedSighting? best = null;
            var bestDist = (long)maxDistance * maxDistance;
            foreach (var (id, entry) in _recent.ToArray())
            {
                if (now - entry.At > FreshMilliseconds)
                {
                    _recent.Remove(id);
                    continue;
                }

                if (string.Equals(id, excludeId, StringComparison.Ordinal))
                {
                    continue;
                }

                var dist = BotTargeting.DistSq(x, y, entry.Sighting.X, entry.Sighting.Y);
                if (dist <= bestDist)
                {
                    best = entry.Sighting;
                    bestDist = dist;
                }
            }

            return best;
        }
    }
}

/// <summary>Where a dot was just seen surviving a fight (and so is now weaker than before).</summary>
public sealed record WeakenedSighting(string DotId, int X, int Y);
