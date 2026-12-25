using System.Globalization;
using System.Net.WebSockets;
using System.Text;
using Microsoft.AspNetCore.Http;

namespace DotArena.Reactions.Host;

/// <summary>
/// The server's side of the player's WebSocket. In: <c>request-id player-index candidates</c>. Out:
/// <c>request-id text</c>, when the plugin's reaction arrives.
/// </summary>
internal sealed class PlayerEndpoint(ArenaHost arena, PlayerMessages messages, bool answersItself)
{
    private readonly SemaphoreSlim _sending = new(1, 1);

    public async Task RunAsync(HttpContext context)
    {
        using var socket = await context.WebSockets.AcceptWebSocketAsync();
        var buffer = new byte[256];
        while (await socket.ReceiveAsync(buffer, context.RequestAborted) is { MessageType: WebSocketMessageType.Text } received)
        {
            var request = Array.ConvertAll(
                Encoding.ASCII.GetString(buffer, 0, received.Count).Split(' '), part => int.Parse(part, CultureInfo.InvariantCulture));
            if (answersItself)
            {
                await SendAsync(socket, request[0], "hello");
                continue;
            }

            messages.Expect(request[0], text => SendAsync(socket, request[0], text));
            arena.Raise(new AdviceRequestedEvent(arena.Players[request[1] % arena.Players.Count], request[0], request[2]));
        }

        await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, null, context.RequestAborted);
    }

    private async ValueTask SendAsync(WebSocket socket, int requestId, string text)
    {
        var message = Encoding.UTF8.GetBytes(requestId.ToString(CultureInfo.InvariantCulture) + " " + text);
        await _sending.WaitAsync();
        try
        {
            await socket.SendAsync(message, WebSocketMessageType.Text, endOfMessage: true, CancellationToken.None);
        }
        finally
        {
            _sending.Release();
        }
    }
}
