using System.Buffers;
using System.Text.Json;

namespace DotArena.Server.Clients;

/// <summary>
/// Projects the authoritative snapshot into one player's client frame. This is the privacy boundary for humans:
/// the frame carries the player's OWN power and stats, but for every other dot only position, kind, cooldown
/// ring, recent-combat and fresh-spawn flags — never power. Scanner hints appear only as coarse bands computed by
/// the host, and only in the frame of the player who holds the Scanner.
/// </summary>
public static class FrameWriter
{
    public const int FlagCooling = 1;
    public const int FlagFought = 2;
    public const int FlagFresh = 4;

    public static byte[] Write(
        ArenaSnapshot snapshot,
        string playerId,
        int viewRadius,
        IReadOnlyList<(string TargetId, int Band)> hints,
        IReadOnlyList<ClientEffect> effects,
        bool paused)
    {
        var buffer = new ArrayBufferWriter<byte>(4096);
        using (var json = new Utf8JsonWriter(buffer))
        {
            json.WriteStartObject();
            json.WriteString("t", "s");
            json.WriteNumber("k", snapshot.Tick);
            json.WriteBoolean("paused", paused);
            var hasMe = snapshot.TryGet(playerId, out var me);
            if (hasMe)
            {
                WriteMe(json, snapshot, me);
            }

            WriteDots(json, snapshot, playerId, hasMe ? me.X : 0, hasMe ? me.Y : 0, viewRadius);
            json.WriteStartArray("h");
            foreach (var (target, band) in hints)
            {
                json.WriteStartArray();
                json.WriteStringValue(target);
                json.WriteNumberValue(band);
                json.WriteEndArray();
            }

            json.WriteEndArray();
            json.WriteStartArray("fx");
            foreach (var fx in effects)
            {
                json.WriteStartArray();
                json.WriteStringValue(fx.Kind);
                json.WriteStringValue(fx.A);
                json.WriteStringValue(fx.B);
                json.WriteNumberValue(fx.X);
                json.WriteNumberValue(fx.Y);
                json.WriteEndArray();
            }

            json.WriteEndArray();
            json.WriteEndObject();
        }

        return buffer.WrittenSpan.ToArray();
    }

    private static void WriteMe(Utf8JsonWriter json, ArenaSnapshot snapshot, DotState me)
    {
        var msPerTick = 1000 / snapshot.Config.TickRate;
        json.WriteStartObject("me");
        json.WriteString("id", me.Id);
        json.WriteNumber("x", me.X);
        json.WriteNumber("y", me.Y);
        json.WriteNumber("p", me.Power);
        json.WriteBoolean("a", me.Alive);
        json.WriteNumber("cd", me.CooldownRemainingTicks * msPerTick);
        json.WriteNumber("cdt", me.CooldownTotalTicks * msPerTick);
        json.WriteNumber("rs", me.RespawnRemainingTicks * msPerTick);
        json.WriteNumber("r", me.AttackRange);
        json.WriteNumber("sp", me.Speed);
        json.WriteNumber("g", me.GrowthMilliPerSecond / 1000.0);
        WriteStrings(json, "lo", me.Loadout);
        if (me.PendingLoadout is { } pending)
        {
            WriteStrings(json, "pl", pending);
        }

        json.WriteEndObject();
    }

    private static void WriteDots(Utf8JsonWriter json, ArenaSnapshot snapshot, string playerId, int x, int y, int radius)
    {
        var visible = snapshot.Within(x, y, radius, maxResults: 800, excludeId: playerId);
        json.WriteStartArray("d");
        foreach (var dot in visible)
        {
            json.WriteStartArray();
            json.WriteStringValue(dot.Id);
            json.WriteNumberValue(dot.X);
            json.WriteNumberValue(dot.Y);
            json.WriteNumberValue(
                (dot.CoolingDown ? FlagCooling : 0) | (dot.RecentlyFought ? FlagFought : 0) | (dot.JustSpawned ? FlagFresh : 0));
            json.WriteNumberValue((int)dot.Kind);
            json.WriteStringValue(dot.Kind == DotKind.Human ? dot.Name : "");
            json.WriteEndArray();
        }

        json.WriteEndArray();
    }

    private static void WriteStrings(Utf8JsonWriter json, string name, IReadOnlyList<string> values)
    {
        json.WriteStartArray(name);
        foreach (var value in values)
        {
            json.WriteStringValue(value);
        }

        json.WriteEndArray();
    }
}

/// <summary>A visual effect for one client: kill/survive/respawn/reject.</summary>
public readonly record struct ClientEffect(string Kind, string A, string B, int X, int Y);
