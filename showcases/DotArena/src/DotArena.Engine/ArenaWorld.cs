using System.Collections.Concurrent;
using System.Diagnostics;
using DotArena.Engine.Rules;
using DotArena.Engine.Simulation;

namespace DotArena.Engine;

/// <summary>
/// The authoritative fixed-step simulation. Any thread may <see cref="Enqueue"/> commands or read
/// <see cref="Snapshot"/>; only the game loop calls <see cref="StepAsync"/>. One step:
/// <list type="number">
///   <item>drain commands in arrival order (joins, leaves, moves, loadouts; attacks are collected);</item>
///   <item>drifter AI; respawns; perk stat refresh;</item>
///   <item>movement and passive growth from server ticks (never client clocks);</item>
///   <item>attacks resolve one by one, atomically, against current state;</item>
///   <item>an immutable snapshot is published.</item>
/// </list>
/// </summary>
public sealed class ArenaWorld
{
    private readonly ConcurrentQueue<ArenaCommand> _commands = new();
    private readonly WorldState _state;
    private readonly PerkSystem _perks;
    private readonly CombatSystem _combat;
    private readonly DrifterBrain _drifters;
    private ArenaSnapshot _snapshot;
    private int _drifterTarget;

    public ArenaWorld(ArenaConfig config, IPerkRules? perks = null)
    {
        ArgumentNullException.ThrowIfNull(config);
        config.Validate();
        Config = config;
        _state = new WorldState(config);
        _perks = new PerkSystem(_state, perks ?? NoPerks.Instance);
        _combat = new CombatSystem(_state, _perks);
        _drifters = new DrifterBrain(_state);
        _drifterTarget = config.Drifters;
        _snapshot = ArenaSnapshot.Empty(config);
    }

    public ArenaConfig Config { get; }

    /// <summary>The state as of the last completed tick. Safe to read from any thread.</summary>
    public ArenaSnapshot Snapshot => Volatile.Read(ref _snapshot);

    public void Enqueue(ArenaCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        _commands.Enqueue(command);
    }

    /// <summary>
    /// Test seam only (reachable from DotArena.Tests through InternalsVisibleTo): mutates one dot's authoritative
    /// state between ticks, e.g. to place it at an exact position or give it an exact power, because spawns are
    /// random. Call it only while no <see cref="StepAsync"/> is running; the change shows in the next snapshot.
    /// </summary>
    internal void MutateDotForTest(string id, Action<Dot> mutate)
    {
        var dot = _state.Find(id) ?? throw new KeyNotFoundException("Unknown dot: " + id);
        mutate(dot);
    }

    public async ValueTask<TickResult> StepAsync(CancellationToken cancellationToken = default)
    {
        var started = Stopwatch.GetTimestamp();
        var events = new List<ArenaEvent>();
        var attacks = new List<AttackCommand>();
        var previous = Snapshot;
        _state.Tick++;
        _perks.BeginTick();

        DrainCommands(attacks, events);
        _drifters.Reconcile(_drifterTarget, events);
        _drifters.Think(previous, attacks);
        Respawn(events);
        ApplyPendingLoadouts(events);
        await _perks.RefreshStatsAsync(events, cancellationToken).ConfigureAwait(false);
        MoveAndGrow();
        await _combat.ResolveAsync(attacks, events, cancellationToken).ConfigureAwait(false);

        var snapshot = BuildSnapshot();
        Volatile.Write(ref _snapshot, snapshot);
        return new TickResult(_state.Tick, events, Stopwatch.GetElapsedTime(started), snapshot);
    }

    private void DrainCommands(List<AttackCommand> attacks, List<ArenaEvent> events)
    {
        while (_commands.TryDequeue(out var command))
        {
            switch (command)
            {
                case AttackCommand attack:
                    attacks.Add(attack);
                    break;
                case MoveCommand move:
                    Move(move);
                    break;
                case JoinCommand join:
                    Join(join, events);
                    break;
                case LeaveCommand leave:
                    _state.Remove(leave.ActorId);
                    break;
                case LoadoutCommand loadout:
                    ApplyLoadout(loadout, events);
                    break;
                case RecomputeModifiersCommand:
                    _state.Dots.ForEach(static d => d.StatsDirty = true);
                    break;
                case SetDriftersCommand drifters:
                    _drifterTarget = Math.Clamp(drifters.Count, 0, 20_000);
                    break;
            }
        }
    }

    private void Join(JoinCommand join, List<ArenaEvent> events)
    {
        var dot = new Dot(join.ActorId, join.Name, join.Kind, join.ControllerId);
        if (_state.Add(dot))
        {
            _state.Spawn(dot);
            events.Add(new DotSpawned(dot.Id, (int)dot.X, (int)dot.Y));
        }
    }

    private void Move(MoveCommand move)
    {
        if (_state.Find(move.ActorId) is not { } dot)
        {
            return;
        }

        var length = Math.Sqrt((move.DirX * move.DirX) + (move.DirY * move.DirY));
        var valid = double.IsFinite(length) && length > 1e-6;
        dot.DirX = valid ? move.DirX / length : 0;
        dot.DirY = valid ? move.DirY / length : 0;
    }

    private void ApplyLoadout(LoadoutCommand command, List<ArenaEvent> events)
    {
        if (_state.Find(command.ActorId) is not { } dot)
        {
            return;
        }

        var perks = command.Perks
            .Where(p => !string.IsNullOrWhiteSpace(p) && _perks.IsAvailable(p))
            .Distinct(StringComparer.Ordinal)
            .Take(Config.MaxPerksPerDot)
            .ToArray();
        var inCombat = _state.Tick - dot.LastCombatTick < Config.Ticks(Config.LoadoutCombatLockMs);
        if (dot.Alive && !inCombat)
        {
            // The new loadout applies at this tick's stat refresh. Re-sending the same loadout changes nothing, so it
            // does not buy an extra evaluation of every perk in it on every tick.
            dot.StatsDirty |= dot.Loadout.Length != perks.Length || dot.Loadout.Except(perks, StringComparer.Ordinal).Any();
            dot.Loadout = perks;
            dot.PendingLoadout = null;
            events.Add(new LoadoutChanged(dot.Id, perks, Deferred: false));
            return;
        }

        dot.PendingLoadout = perks;
        events.Add(new LoadoutChanged(dot.Id, perks, Deferred: true));
    }

    /// <summary>A loadout deferred by the combat lock applies as soon as the lock has passed (or at respawn).</summary>
    private void ApplyPendingLoadouts(List<ArenaEvent> events)
    {
        var lockTicks = Config.Ticks(Config.LoadoutCombatLockMs);
        foreach (var dot in _state.Dots)
        {
            if (dot.Alive && dot.PendingLoadout is { } pending && _state.Tick - dot.LastCombatTick >= lockTicks)
            {
                dot.Loadout = pending;
                dot.PendingLoadout = null;
                dot.StatsDirty = true;
                events.Add(new LoadoutChanged(dot.Id, pending, Deferred: false));
            }
        }
    }

    private void Respawn(List<ArenaEvent> events)
    {
        foreach (var dot in _state.Dots)
        {
            if (!dot.Alive && _state.Tick >= dot.RespawnAtTick)
            {
                _state.Spawn(dot);
                if (dot.Kind == DotKind.Drifter)
                {
                    DrifterBrain.Steer(dot, _state.Random);
                }

                events.Add(new DotSpawned(dot.Id, (int)dot.X, (int)dot.Y));
            }
        }
    }

    private void MoveAndGrow()
    {
        var rate = Config.TickRate;
        foreach (var dot in _state.Dots)
        {
            if (!dot.Alive)
            {
                continue;
            }

            var step = (double)_state.EffectiveSpeed(dot) / rate;
            dot.X = Math.Clamp(dot.X + (dot.DirX * step), 0, Config.Width);
            dot.Y = Math.Clamp(dot.Y + (dot.DirY * step), 0, Config.Height);

            dot.GrowthMilli += Math.Max(0, _state.EffectiveGrowthMilliPerSecond(dot)) / rate;
            if (dot.GrowthMilli >= 1000)
            {
                dot.Power = (int)Math.Min(Config.MaxPower, (long)dot.Power + (dot.GrowthMilli / 1000));
                dot.GrowthMilli %= 1000;
            }
        }
    }

    private ArenaSnapshot BuildSnapshot()
    {
        var tick = _state.Tick;
        var recent = Config.Ticks(Config.RecentCombatMs);
        var fresh = Config.Ticks(Config.JustSpawnedMs);
        var dots = new DotState[_state.Dots.Count];
        for (var i = 0; i < dots.Length; i++)
        {
            var d = _state.Dots[i];
            dots[i] = new DotState(
                d.Id,
                d.Name,
                d.Kind,
                d.ControllerId,
                (int)d.X,
                (int)d.Y,
                d.Power,
                d.Alive,
                d.Alive && d.CoolingDown(tick),
                d.Alive && tick - d.LastCombatTick < recent,
                d.Alive && tick - d.SpawnTick < fresh,
                d.Alive ? Math.Max(0, d.CooldownUntilTick - tick) : 0,
                _state.EffectiveCooldownTicks(d),
                d.Alive ? 0 : Math.Max(0, d.RespawnAtTick - tick),
                _state.EffectiveRange(d),
                _state.EffectiveSpeed(d),
                _state.EffectiveGrowthMilliPerSecond(d),
                d.Loadout,
                d.PendingLoadout);
        }

        return new ArenaSnapshot(tick, Config, dots);
    }
}
