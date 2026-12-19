using System.Threading.Channels;

namespace DotArena.Server.Clients;

/// <summary>
/// One connected human. Outbound frames go through a tiny bounded channel that drops the oldest frame, so a
/// slow browser can never back-pressure the game loop.
/// </summary>
public sealed class PlayerSession(string id, string token, string name)
{
    public const int OutboundCapacity = 4;

    private readonly CancellationTokenSource _closing = new();
    private object? _panelOwner;
    private readonly object _gate = new();
    private readonly List<ClientEffect> _effects = [];

    public string Id { get; } = id;

    public string Token { get; } = token;

    public string Name { get; } = name;

    /// <summary>The client address the player joined from (per-address limits).</summary>
    public string Address { get; init; } = "";

    public int SentCatalogVersion { get; set; } = -1;

    /// <summary>Consecutive frames sent while the outbound queue was already full.</summary>
    public int UnreadFrames { get; set; }

    /// <summary>Cancelled when the host disconnects this player (for example because it stopped reading).</summary>
    public CancellationToken Closing => _closing.Token;

    public long LastInputTicks { get; set; }

    public int InputsThisSecond { get; set; }

    public Channel<byte[]> Outbound { get; } = Channel.CreateBounded<byte[]>(
        new BoundedChannelOptions(OutboundCapacity) { FullMode = BoundedChannelFullMode.DropOldest, SingleReader = true });

    public void Disconnect() => _closing.Cancel();

    /// <summary>
    /// Claims the player's plugin panel for one Blazor circuit. A second circuit for the same token gets
    /// <see langword="false"/>, so one page cannot run many panel sandboxes.
    /// </summary>
    public bool TryClaimPanel(object owner)
        => ReferenceEquals(Interlocked.CompareExchange(ref _panelOwner, owner, null) ?? owner, owner);

    public void ReleasePanel(object owner) => Interlocked.CompareExchange(ref _panelOwner, null, owner);

    public void AddEffect(ClientEffect effect)
    {
        lock (_gate)
        {
            if (_effects.Count < 256)
            {
                _effects.Add(effect);
            }
        }
    }

    public ClientEffect[] DrainEffects()
    {
        lock (_gate)
        {
            var drained = _effects.ToArray();
            _effects.Clear();
            return drained;
        }
    }
}
