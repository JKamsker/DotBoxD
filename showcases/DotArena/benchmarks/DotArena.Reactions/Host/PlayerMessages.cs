using System.Collections.Concurrent;

namespace DotArena.Reactions.Host;

/// <summary>Delivers a message to the player whose request it answers.</summary>
internal sealed class PlayerMessages : IPlayerMessages
{
    private readonly ConcurrentDictionary<int, Func<string, ValueTask>> _waiting = new();

    /// <summary>The last event that did not reach the plugin, if any. Its player never gets an answer.</summary>
    public string? LastEventFailure { get; private set; }

    public void Expect(int requestId, Func<string, ValueTask> deliver) => _waiting[requestId] = deliver;

    public ValueTask SendAsync(int requestId, string text, CancellationToken ct = default)
        => _waiting.TryRemove(requestId, out var deliver) ? deliver(text) : ValueTask.CompletedTask;

    public void EventFailed(Exception exception) => LastEventFailure = exception.Message;
}
