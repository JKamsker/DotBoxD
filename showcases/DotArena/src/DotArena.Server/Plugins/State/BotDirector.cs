using System.Globalization;
using System.Text.RegularExpressions;
using DotArena.Contracts.Ipc;
using DotArena.Server.Game;
using DotArena.Server.Operator;

namespace DotArena.Server.Plugins.State;

/// <summary>
/// Owns plugin bots. The HOST spawns them (per operator-configured counts) for behaviors a connected plugin
/// registered, and despawns them when that plugin disconnects. A plugin can only steer bots it owns: intents for
/// any other id are dropped. Attacks get host-assigned sequence numbers and go through the same validation as a
/// human's attack.
/// Intents are coalesced to the latest one per bot and handed to the world once per tick, so the host's work per
/// tick is bounded by the number of bots, however often a plugin calls.
/// A behavior name belongs to one plugin for the host's lifetime; <c>reserved</c> (behavior to plugin name) binds
/// names before any plugin connects.
/// </summary>
public sealed partial class BotDirector(
    ArenaWorld world, SimulationGate gate, ArenaMetrics metrics, IEnumerable<KeyValuePair<string, string>>? reserved = null)
{
    private readonly object _gate = new();
    private readonly NameClaims _claims = new(reserved, MaxBehaviorsPerOwner);
    private readonly Dictionary<string, int> _desired = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _behaviorOwners = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (string Behavior, string Owner)> _bots = new(StringComparer.Ordinal);
    private readonly Dictionary<string, long> _sequences = new(StringComparer.Ordinal);
    private readonly Dictionary<string, BotIntent> _pending = new(StringComparer.Ordinal);
    private int _mode = SensingModes.Pushdown;
    private int _nextBot;

    public int Mode => Volatile.Read(ref _mode);

    public int SenseRadius { get; set; } = 400;

    public void SetDesired(string behavior, int count)
    {
        lock (_gate)
        {
            _desired[behavior] = Math.Clamp(count, 0, 2000);
            ReconcileLocked();
        }
    }

    public IReadOnlyDictionary<string, int> Desired()
    {
        lock (_gate)
        {
            return new Dictionary<string, int>(_desired, StringComparer.Ordinal);
        }
    }

    public void SetMode(int mode)
        => Volatile.Write(ref _mode, SensingModes.IsKnown(mode) ? mode : SensingModes.Pushdown);

    public int RegisterBehaviors(string owner, IReadOnlyList<string> behaviors)
    {
        lock (_gate)
        {
            var accepted = 0;
            var changed = false;
            // A behavior belongs to one plugin for the host's lifetime, and a plugin claims at most MaxBehaviorsPerOwner.
            foreach (var behavior in behaviors.Take(MaxBehaviorsPerOwner))
            {
                if (behavior is null || !BehaviorName().IsMatch(behavior) || !_claims.TryClaim(behavior, owner))
                {
                    continue;
                }

                changed |= _behaviorOwners.TryAdd(behavior, owner);
                _desired.TryAdd(behavior, 0);
                accepted++;
            }

            // Re-offering the same behaviors is free: reconciling walks every bot under the lock the tick also takes.
            if (changed)
            {
                ReconcileLocked();
            }

            return accepted;
        }
    }

    public void RemoveOwner(string owner)
    {
        lock (_gate)
        {
            foreach (var behavior in _behaviorOwners.Where(b => b.Value == owner).Select(b => b.Key).ToArray())
            {
                _behaviorOwners.Remove(behavior);
                if (_desired.GetValueOrDefault(behavior) == 0)
                {
                    _desired.Remove(behavior);
                }
            }

            ReconcileLocked();
        }
    }

    public BotAssignment[] Assignments(string owner)
    {
        lock (_gate)
        {
            return [.. _bots.Where(b => b.Value.Owner == owner)
                .OrderBy(b => b.Key, StringComparer.Ordinal)
                .Select(b => new BotAssignment(b.Key, b.Value.Behavior))];
        }
    }

    /// <summary>The behavior a bot was spawned for, or null if <paramref name="botId"/> is not a current bot.</summary>
    public string? BehaviorOf(string botId)
    {
        lock (_gate)
        {
            return _bots.TryGetValue(botId, out var bot) ? bot.Behavior : null;
        }
    }

    public bool Owns(string owner, string botId)
    {
        lock (_gate)
        {
            return _bots.TryGetValue(botId, out var bot) && bot.Owner == owner;
        }
    }

    public int Submit(string owner, IReadOnlyList<BotIntent> intents)
    {
        var accepted = 0;
        lock (_gate)
        {
            foreach (var intent in intents.Take(_bots.Count))
            {
                if (intent?.BotId is null || !_bots.TryGetValue(intent.BotId, out var bot) || bot.Owner != owner)
                {
                    continue;
                }

                _pending[intent.BotId] = intent;
                accepted++;
            }
        }

        return accepted;
    }

    /// <summary>Bots with an intent waiting for the next tick (at most one each).</summary>
    public int PendingIntentCount
    {
        get
        {
            lock (_gate)
            {
                return _pending.Count;
            }
        }
    }

    /// <summary>Hands the latest intent of every bot to the world. Called once per tick, before the world steps.</summary>
    public void FlushIntents()
    {
        lock (_gate)
        {
            foreach (var intent in _pending.Values)
            {
                if (!_bots.ContainsKey(intent.BotId))
                {
                    continue;
                }

                world.Enqueue(new MoveCommand(intent.BotId, Math.Clamp(intent.MoveX, -100, 100), Math.Clamp(intent.MoveY, -100, 100)));
                if (!string.IsNullOrEmpty(intent.AttackTargetId))
                {
                    var seq = _sequences[intent.BotId] = _sequences.GetValueOrDefault(intent.BotId) + 1;
                    world.Enqueue(new AttackCommand(intent.BotId, intent.AttackTargetId, seq));
                }
            }

            _pending.Clear();
        }
    }

    public BotDirective Directive()
        => new(Mode, Volatile.Read(ref _comparisonId), ComparisonIterations, SenseRadius);

    private void ReconcileLocked()
    {
        foreach (var (behavior, desired) in _desired)
        {
            var owner = _behaviorOwners.GetValueOrDefault(behavior);
            var current = _bots.Where(b => b.Value.Behavior == behavior).Select(b => b.Key).ToList();
            foreach (var botId in current.Where(id => owner is null || _bots[id].Owner != owner).ToArray())
            {
                Despawn(botId);
                current.Remove(botId);
            }

            var target = owner is null ? 0 : desired;
            for (var i = current.Count; i < target; i++)
            {
                var id = "b-" + behavior + "-" + (++_nextBot).ToString(CultureInfo.InvariantCulture);
                _bots[id] = (behavior, owner!);
                world.Enqueue(new JoinCommand(id, behavior, DotKind.PluginBot, owner));
            }

            foreach (var botId in current.Skip(target).ToArray())
            {
                Despawn(botId);
            }
        }
    }

    private void Despawn(string botId)
    {
        _bots.Remove(botId);
        _sequences.Remove(botId);
        _pending.Remove(botId);
        world.Enqueue(new LeaveCommand(botId));
    }

    private const int MaxBehaviorsPerOwner = 16;

    // \z, not $: "$" also matches before a final newline.
    [GeneratedRegex(@"^[a-z][a-z0-9-]{0,23}\z")]
    private static partial Regex BehaviorName();
}
