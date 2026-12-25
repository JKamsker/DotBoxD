using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Net.WebSockets;
using System.Text;

namespace DotArena.Reactions.Client;

/// <summary>
/// A player on a WebSocket with a simulated ping: half of it passes before a request leaves and half after an answer
/// arrives. The time of an answer runs from the player's action to the moment the player sees the reaction.
/// </summary>
internal sealed class Player : IAsyncDisposable
{
    private static readonly TimeSpan s_patience = TimeSpan.FromSeconds(30);

    private readonly ClientWebSocket _socket = new();
    private readonly SemaphoreSlim _sending = new(1, 1);
    private readonly ConcurrentDictionary<int, TaskCompletionSource<string>> _waiting = new();
    private readonly TimeSpan _oneWay;
    private Task _receiving = Task.CompletedTask;
    private int _requests;

    private Player(TimeSpan ping) => _oneWay = ping / 2;

    public static async Task<Player> ConnectAsync(Uri server, TimeSpan ping)
    {
        var player = new Player(ping);
        await player._socket.ConnectAsync(server, CancellationToken.None);
        player._receiving = player.ReceiveAsync();
        return player;
    }

    /// <summary>Acts and waits for the reaction. Throws when the plugin reports a failure or nothing comes back.</summary>
    public async Task<(TimeSpan Elapsed, string Text)> AskAsync(int candidates)
    {
        var id = Interlocked.Increment(ref _requests);
        var answer = _waiting[id] = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var started = Stopwatch.GetTimestamp();
        await TravelAsync();
        await SendAsync(string.Create(CultureInfo.InvariantCulture, $"{id} {id} {candidates}"));
        var text = await answer.Task.WaitAsync(s_patience);
        await TravelAsync();
        return text.StartsWith(Program.FailurePrefix, StringComparison.Ordinal)
            ? throw new InvalidOperationException(text)
            : (Stopwatch.GetElapsedTime(started), text);
    }

    public async ValueTask DisposeAsync()
    {
        await _socket.CloseAsync(WebSocketCloseStatus.NormalClosure, null, CancellationToken.None);
        await _receiving;
        _socket.Dispose();
    }

    private async Task SendAsync(string message)
    {
        await _sending.WaitAsync();
        try
        {
            await _socket.SendAsync(Encoding.ASCII.GetBytes(message), WebSocketMessageType.Text, endOfMessage: true, CancellationToken.None);
        }
        finally
        {
            _sending.Release();
        }
    }

    private async Task ReceiveAsync()
    {
        var buffer = new byte[4096];
        while (await _socket.ReceiveAsync(buffer, CancellationToken.None) is { MessageType: WebSocketMessageType.Text } received)
        {
            var parts = Encoding.UTF8.GetString(buffer, 0, received.Count).Split(' ', 2);
            if (_waiting.TryRemove(int.Parse(parts[0], CultureInfo.InvariantCulture), out var answer))
            {
                answer.TrySetResult(parts[1]);
            }
        }
    }

    // Task.Delay may wake slightly early.
    private async Task TravelAsync()
    {
        var started = Stopwatch.GetTimestamp();
        while (_oneWay - Stopwatch.GetElapsedTime(started) is var left && left > TimeSpan.Zero)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(Math.Ceiling(left.TotalMilliseconds)));
        }
    }
}
