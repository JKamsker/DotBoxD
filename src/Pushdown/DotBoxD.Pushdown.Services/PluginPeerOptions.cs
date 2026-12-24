using DotBoxD.Services.Peer;

namespace DotBoxD.Pushdown.Services;

/// <summary>
/// The bounded <see cref="RpcPeerOptions"/> profile for an untrusted plugin peer — what
/// <see cref="PluginConnectionHost{TConnection}"/> uses when it is given no options. Use it to run the same
/// boundary by hand (<c>RpcMessagePackIpc.Listen(transport, configurePeer, PluginPeerOptions.CreateDefault())</c>),
/// or to change individual limits without restating the rest:
/// <c>new RpcPeerOptions(PluginPeerOptions.CreateDefault()) { MaxConcurrentInboundDispatch = 8 }</c>.
/// </summary>
public static class PluginPeerOptions
{
    /// <summary>Concurrent inbound handlers per plugin connection.</summary>
    private const int DefaultMaxConcurrentInboundDispatch = 64;

    /// <summary>Decoded collection elements per plugin payload (wire bytes alone do not bound decoded size).</summary>
    private const long DefaultMaxInboundDecodedElements = 64 * 1024;

    /// <summary>Protocol violations per second before the plugin is disconnected.</summary>
    private const int DefaultMaxProtocolErrorsPerSecond = 256;

    /// <summary>Inbound stream handles one plugin request may declare.</summary>
    private const int DefaultMaxInboundStreamsPerRequest = 4;

    /// <summary>Active inbound stream receivers per plugin connection.</summary>
    private const int DefaultMaxInboundStreamsPerPeer = 16;

    /// <summary>
    /// Inbound stream bytes (buffered plus granted credit) per plugin connection: 64 MiB, the same budget
    /// <see cref="RpcPeerOptions.DefaultMaxInboundBytes"/> gives queued request frames. Waiting readers may each take
    /// one frame beyond it, so the hard ceiling is 64 MiB + 16 streams × 16 MiB = 320 MiB.
    /// </summary>
    private const long DefaultMaxInboundStreamBufferedBytes = 64L * 1024 * 1024;

    /// <summary>
    /// Frames the host may have waiting to be written to a plugin that is not reading: above
    /// <see cref="RpcPeerOptions.DefaultMaxPendingRequests"/> pending calls plus their responses and stream control
    /// frames, so only a plugin that has stopped reading reaches it.
    /// </summary>
    private const int DefaultMaxPendingOutboundFrames = 8192;

    /// <summary>Response streams of host-to-plugin calls a plugin connection may have open.</summary>
    private const int DefaultMaxResponseStreamsPerPeer = 16;

    /// <summary>How long a disconnect waits for handlers that ignore cancellation before cleanup proceeds.</summary>
    private static readonly TimeSpan DefaultInboundDrainTimeout = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Creates a new instance of the plugin-boundary profile. It keeps the low-allocation server profile's infinite
    /// request timeout but not its disabled handler cancellation or unbounded inbound queue: an unbounded queue
    /// dispatches every request immediately with no cap on concurrent work or buffered bytes, which a plugin
    /// flooding requests could use to grow host memory without bound. Inbound work is bounded by the library's
    /// queue capacity and <see cref="RpcPeerOptions.MaxInboundBytes"/>, with concurrent (not serial) dispatch so
    /// long-held calls do not block later ones. Handler cancellation is on, so an abandoned call or a disconnect
    /// frees its dispatch slot and lets the plugin's session be disposed. Decoded payload size, protocol-error rate,
    /// teardown drain time, inbound stream count and inbound stream memory are bounded as well, and so is the
    /// backlog of frames waiting to be written to a plugin that has stopped reading.
    /// </summary>
    public static RpcPeerOptions CreateDefault() => new()
    {
        RequestTimeout = Timeout.InfiniteTimeSpan,
        DisableInboundRequestCancellation = false,
        InboundQueueCapacity = RpcPeerOptions.DefaultInboundQueueCapacity,
        MaxInboundBytes = RpcPeerOptions.DefaultMaxInboundBytes,
        MaxConcurrentInboundDispatch = DefaultMaxConcurrentInboundDispatch,
        InboundDrainTimeout = DefaultInboundDrainTimeout,
        MaxInboundDecodedElements = DefaultMaxInboundDecodedElements,
        MaxProtocolErrorsPerSecond = DefaultMaxProtocolErrorsPerSecond,
        MaxInboundStreamsPerRequest = DefaultMaxInboundStreamsPerRequest,
        MaxInboundStreamsPerPeer = DefaultMaxInboundStreamsPerPeer,
        MaxInboundStreamBufferedBytes = DefaultMaxInboundStreamBufferedBytes,
        MaxResponseStreamsPerPeer = DefaultMaxResponseStreamsPerPeer,
        MaxPendingOutboundFrames = DefaultMaxPendingOutboundFrames,
    };
}
