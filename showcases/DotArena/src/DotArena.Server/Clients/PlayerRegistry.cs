using System.Collections.Concurrent;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using DotArena.Server.Game;

namespace DotArena.Server.Clients;

/// <summary>
/// Human players. A page load mints an unguessable token; the WebSocket and the Blazor plugin panel both bind
/// to the player through that token, so a browser can only ever act as (and see the panel of) its own dot.
/// Everything an anonymous client can make the host hold is bounded: unused tokens expire and are capped, the number
/// of players (in total and per address) is capped, and a player who stops reading frames is disconnected.
/// </summary>
public sealed class PlayerRegistry(ArenaRuntime runtime)
{
    private readonly ConcurrentDictionary<string, PlayerSession> _byToken = new(StringComparer.Ordinal);
    public const int MaxIssuedTokens = 4096;
    public const int TokenLifetimeMs = 120_000;

    // Frames a player may leave unread (the whole outbound queue, every frame) before it is disconnected.
    private const int MaxUnreadFrames = 30;

    private readonly ConcurrentDictionary<string, long> _issued = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _perAddress = new(StringComparer.Ordinal);
    private readonly object _joinGate = new();
    private int _joined;
    private CatalogBytes? _catalog;
    private int _next;

    public int Count => _byToken.Count;

    /// <summary>Tokens handed out and not yet used.</summary>
    public int PendingTokens => _issued.Count;

    public string IssueToken()
    {
        if (_issued.Count >= MaxIssuedTokens)
        {
            PruneTokens();
        }

        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
        _issued[token] = Environment.TickCount64 + TokenLifetimeMs;
        return token;
    }

    /// <summary>Joins with a fresh token, or returns <see langword="null"/> with the reason it was refused.</summary>
    public PlayerSession? Join(string token, string name, string address, out string? refusal)
    {
        refusal = null;
        if (!_issued.TryRemove(token, out var expires) || expires < Environment.TickCount64)
        {
            refusal = "unknown or expired token";
            return null;
        }

        lock (_joinGate)
        {
            var fromAddress = _perAddress.GetValueOrDefault(address);
            if (_joined >= runtime.Options.MaxPlayers || fromAddress >= runtime.Options.MaxPlayersPerAddress)
            {
                refusal = "the arena is full";
                return null;
            }

            _perAddress[address] = fromAddress + 1;
            _joined++;
        }

        var id = "p-" + Interlocked.Increment(ref _next).ToString(CultureInfo.InvariantCulture);
        var session = new PlayerSession(id, token, name) { Address = address };
        _byToken[token] = session;
        runtime.World.Enqueue(new JoinCommand(id, name, DotKind.Human, ControllerId: null));
        runtime.Metrics.Lifecycle.Add($"player {name} joined as {id}");
        return session;
    }

    public PlayerSession? FindByToken(string token) => _byToken.GetValueOrDefault(token);

    public void Leave(PlayerSession session)
    {
        if (_byToken.TryRemove(session.Token, out _))
        {
            lock (_joinGate)
            {
                _joined--;
                var left = _perAddress.GetValueOrDefault(session.Address) - 1;
                if (left > 0)
                {
                    _perAddress[session.Address] = left;
                }
                else
                {
                    _perAddress.Remove(session.Address);
                }
            }

            runtime.World.Enqueue(new LeaveCommand(session.Id));
            runtime.Hints.Forget(session.Id);
        }
    }

    public void OnTick(TickResult result)
    {
        if (_byToken.IsEmpty)
        {
            return;
        }

        var snapshot = result.Snapshot;
        var viewRadius = runtime.Options.ViewRadius;
        foreach (var player in _byToken.Values)
        {
            Collect(player, result, snapshot, viewRadius);
        }

        if (result.Tick % Math.Max(1, runtime.Options.FrameEveryTicks) != 0)
        {
            return;
        }

        var paused = runtime.Gate.IsPaused;
        foreach (var player in _byToken.Values)
        {
            SendCatalogIfChanged(player);
            var frame = FrameWriter.Write(
                snapshot, player.Id, viewRadius, runtime.Hints.For(player.Id, snapshot.Tick), player.DrainEffects(), paused);
            player.Outbound.Writer.TryWrite(frame);
            DisconnectIfNotReading(player);
            Interlocked.Increment(ref runtime.Metrics.ClientFrames);
            Interlocked.Add(ref runtime.Metrics.ClientBytes, frame.Length);
        }
    }

    // A client whose queue stays full is not reading; its socket and buffers are released instead of kept forever.
    private void DisconnectIfNotReading(PlayerSession player)
    {
        player.UnreadFrames = player.Outbound.Reader.Count >= PlayerSession.OutboundCapacity ? player.UnreadFrames + 1 : 0;
        if (player.UnreadFrames == MaxUnreadFrames)
        {
            runtime.Metrics.Lifecycle.Add($"player {player.Name} ({player.Id}) disconnected: not reading frames");
            player.Disconnect();
        }
    }

    // Expired tokens go first; if every token is still fresh, the oldest half goes.
    private void PruneTokens()
    {
        var now = Environment.TickCount64;
        foreach (var (token, expires) in _issued)
        {
            if (expires < now)
            {
                _issued.TryRemove(token, out _);
            }
        }

        if (_issued.Count >= MaxIssuedTokens)
        {
            foreach (var (token, _) in _issued.OrderBy(t => t.Value).Take(MaxIssuedTokens / 2).ToArray())
            {
                _issued.TryRemove(token, out _);
            }
        }
    }

    private static void Collect(PlayerSession player, TickResult result, ArenaSnapshot snapshot, int viewRadius)
    {
        var hasMe = snapshot.TryGet(player.Id, out var me);
        var radiusSq = (long)viewRadius * viewRadius;
        foreach (var e in result.Events)
        {
            switch (e)
            {
                case CombatResolved c when hasMe && ArenaSnapshot.DistSq(me.X, me.Y, c.X, c.Y) <= radiusSq:
                    player.AddEffect(new ClientEffect(c.DefenderKilled ? "k" : "s", c.AttackerId, c.DefenderId, c.X, c.Y));
                    break;
                case DotSpawned s when s.DotId == player.Id || (hasMe && ArenaSnapshot.DistSq(me.X, me.Y, s.X, s.Y) <= radiusSq):
                    player.AddEffect(new ClientEffect("r", s.DotId, "", s.X, s.Y));
                    break;
                case AttackRejected r when r.ActorId == player.Id:
                    player.AddEffect(new ClientEffect("x", r.TargetId, r.Reason.ToString(), 0, 0));
                    break;
                case LoadoutChanged l when l.DotId == player.Id:
                    player.AddEffect(new ClientEffect(l.Deferred ? "ld" : "la", string.Join(',', l.Active), "", 0, 0));
                    break;
            }
        }
    }

    private void SendCatalogIfChanged(PlayerSession player)
    {
        var version = runtime.Perks.Version;
        if (player.SentCatalogVersion == version)
        {
            return;
        }

        player.SentCatalogVersion = version;
        player.Outbound.Writer.TryWrite(CatalogMessage(version));
    }

    // Serialized once per catalog version and shared by every player, not rebuilt per player.
    private byte[] CatalogMessage(int version)
    {
        var cached = Volatile.Read(ref _catalog);
        if (cached is not null && cached.Version == version)
        {
            return cached.Bytes;
        }

        var perks = runtime.Perks.Active().Select(p => new { id = p.Id, name = p.Name, desc = p.Description });
        var bytes = JsonSerializer.SerializeToUtf8Bytes(new { t = "perks", max = runtime.World.Config.MaxPerksPerDot, list = perks });
        Volatile.Write(ref _catalog, new CatalogBytes(version, bytes));
        return bytes;
    }
}

internal sealed record CatalogBytes(int Version, byte[] Bytes);
