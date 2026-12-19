using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using DotArena.Server.Game;

namespace DotArena.Server.Clients;

/// <summary>
/// The human client protocol over a WebSocket. Inputs are tiny JSON messages, size- and rate-limited, and turned
/// into engine commands; the authoritative world validates everything (range, cooldown, liveness, duplicates).
/// <code>
/// client -&gt; {"t":"move","x":-1..1,"y":-1..1} | {"t":"attack","id":"d-7","seq":12} | {"t":"loadout","perks":["armor"]}
/// server -&gt; {"t":"welcome",...} | {"t":"perks",...} | {"t":"s",...frame...}
/// </code>
/// </summary>
public static class PlayerSocket
{
    private const int MaxMessageBytes = 1024;
    private const int MaxInputsPerSecond = 60;

    public static async Task RunAsync(HttpContext context, ArenaRuntime runtime)
    {
        var token = context.Request.Query["token"].ToString();
        var name = CleanName(context.Request.Query["name"].ToString());
        if (!context.WebSockets.IsWebSocketRequest)
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            return;
        }

        var address = context.Connection.RemoteIpAddress?.ToString() ?? "";
        if (runtime.Players.Join(token, name, address, out var refusal) is not { } player)
        {
            context.Response.StatusCode = refusal == "the arena is full" ? StatusCodes.Status503ServiceUnavailable : StatusCodes.Status400BadRequest;
            return;
        }

        using var socket = await context.WebSockets.AcceptWebSocketAsync().ConfigureAwait(false);
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted, player.Closing);
        try
        {
            await SendAsync(socket, Welcome(runtime, player), cts.Token).ConfigureAwait(false);
            var sender = PumpAsync(socket, player, cts.Token);
            await ReceiveAsync(socket, runtime, player, cts.Token).ConfigureAwait(false);
            await cts.CancelAsync().ConfigureAwait(false);
            await sender.ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is OperationCanceledException or WebSocketException)
        {
        }
        finally
        {
            runtime.Players.Leave(player);
        }
    }

    private static async Task PumpAsync(WebSocket socket, PlayerSession player, CancellationToken ct)
    {
        try
        {
            await foreach (var frame in player.Outbound.Reader.ReadAllAsync(ct).ConfigureAwait(false))
            {
                await SendAsync(socket, frame, ct).ConfigureAwait(false);
            }
        }
        catch (Exception ex) when (ex is OperationCanceledException or WebSocketException)
        {
        }
    }

    private static async Task ReceiveAsync(WebSocket socket, ArenaRuntime runtime, PlayerSession player, CancellationToken ct)
    {
        var buffer = new byte[MaxMessageBytes];
        while (socket.State == WebSocketState.Open && !ct.IsCancellationRequested)
        {
            var result = await socket.ReceiveAsync(buffer, ct).ConfigureAwait(false);
            if (result.MessageType == WebSocketMessageType.Close)
            {
                return;
            }

            if (!result.EndOfMessage)
            {
                await socket.CloseAsync(WebSocketCloseStatus.MessageTooBig, "message too large", ct).ConfigureAwait(false);
                return;
            }

            if (AllowInput(player))
            {
                ClientInput.Apply(runtime, player, buffer.AsSpan(0, result.Count));
            }
        }
    }

    private static bool AllowInput(PlayerSession player)
    {
        var second = Environment.TickCount64 / 1000;
        if (second != player.LastInputTicks)
        {
            player.LastInputTicks = second;
            player.InputsThisSecond = 0;
        }

        return ++player.InputsThisSecond <= MaxInputsPerSecond;
    }

    private static byte[] Welcome(ArenaRuntime runtime, PlayerSession player)
    {
        var c = runtime.World.Config;
        return JsonSerializer.SerializeToUtf8Bytes(new
        {
            t = "welcome",
            id = player.Id,
            name = player.Name,
            w = c.Width,
            h = c.Height,
            tickRate = c.TickRate,
            range = c.AttackRange,
            cooldownMs = c.CooldownMs,
            growth = c.GrowthPerSecond,
            maxPerks = c.MaxPerksPerDot,
            respawnMs = c.RespawnDelayMs
        });
    }

    private static Task SendAsync(WebSocket socket, byte[] payload, CancellationToken ct)
        => socket.SendAsync(payload, WebSocketMessageType.Text, endOfMessage: true, ct);

    private static string CleanName(string raw)
    {
        var cleaned = new StringBuilder();
        foreach (var ch in raw.Trim())
        {
            if ((char.IsLetterOrDigit(ch) || ch is ' ' or '-' or '_') && cleaned.Length < 16)
            {
                cleaned.Append(ch);
            }
        }

        return cleaned.Length > 0 ? cleaned.ToString() : "player";
    }
}
