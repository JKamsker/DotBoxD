using System.Text.Json;
using DotArena.Server.Game;

namespace DotArena.Server.Clients;

/// <summary>
/// Parses one client message into an engine command for the sending player only. Anything malformed is
/// dropped silently. Clients can request things; they can never set power, position or cooldown.
/// </summary>
internal static class ClientInput
{
    public static void Apply(ArenaRuntime runtime, PlayerSession player, ReadOnlySpan<byte> message)
    {
        try
        {
            var reader = new Utf8JsonReader(message, new JsonReaderOptions { MaxDepth = 4 });
            using var doc = JsonDocument.ParseValue(ref reader);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("t", out var type))
            {
                return;
            }

            switch (type.GetString())
            {
                case "move":
                    runtime.World.Enqueue(new MoveCommand(player.Id, Number(root, "x"), Number(root, "y")));
                    break;
                case "attack" when root.TryGetProperty("id", out var target) && target.ValueKind == JsonValueKind.String &&
                                   root.TryGetProperty("seq", out var seq) && seq.TryGetInt64(out var sequence):
                    runtime.World.Enqueue(new AttackCommand(player.Id, target.GetString()!, sequence));
                    break;
                case "loadout" when root.TryGetProperty("perks", out var perks) && perks.ValueKind == JsonValueKind.Array:
                    var ids = perks.EnumerateArray()
                        .Where(p => p.ValueKind == JsonValueKind.String)
                        .Select(p => p.GetString()!)
                        .Take(8)
                        .ToArray();
                    runtime.World.Enqueue(new LoadoutCommand(player.Id, ids));
                    break;
            }
        }
        catch (JsonException)
        {
        }
    }

    private static double Number(JsonElement root, string name)
        => root.TryGetProperty(name, out var value) && value.TryGetDouble(out var number) && double.IsFinite(number)
            ? Math.Clamp(number, -1, 1)
            : 0;
}
