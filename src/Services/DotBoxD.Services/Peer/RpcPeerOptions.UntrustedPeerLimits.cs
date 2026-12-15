namespace DotBoxD.Services.Peer;

// Limits that only matter when the remote peer is untrusted (for example a plugin process). Each defaults to
// the earlier unbounded behavior so existing trusted peers are unaffected; PluginConnectionHost's plugin
// profile turns them on.
public sealed partial class RpcPeerOptions
{
    private TimeSpan _inboundDrainTimeout = Timeout.InfiniteTimeSpan;
    private long? _maxInboundDecodedElements;
    private int? _maxProtocolErrorsPerSecond;

    /// <summary>
    /// How long peer teardown (remote close, <see cref="RpcPeer.DisposeAsync"/>) waits for in-flight inbound
    /// handlers to finish after cancelling them. When it elapses, <see cref="RpcPeer.Disconnected"/> is raised
    /// and teardown completes anyway; handlers that ignore cancellation are abandoned (their late responses
    /// are discarded) and their instance cleanup runs when they finish. The default,
    /// <see cref="Timeout.InfiniteTimeSpan"/>, waits for every handler, as earlier releases did; set a finite
    /// value at an untrusted boundary so a stuck handler cannot hold the connection's cleanup open forever.
    /// </summary>
    public TimeSpan InboundDrainTimeout
    {
        get => _inboundDrainTimeout;
        init => _inboundDrainTimeout = RpcPeerOptionGuards.RequireTimeout(
            value,
            nameof(InboundDrainTimeout),
            "Inbound drain timeout");
    }

    /// <summary>
    /// Maximum collection elements (array items plus map keys and values, over all nesting levels) one inbound
    /// request's arguments may declare. Checked before any argument is decoded, using the serializer's
    /// <see cref="Serialization.IPayloadElementBudget"/>; an over-budget request is answered with a protocol
    /// error and counts toward <see cref="MaxProtocolErrorsPerSecond"/>. Wire-byte limits alone do not bound
    /// decoded size: one-byte elements let a frame expand into millions of objects. <see langword="null"/>
    /// (the default) disables the check; serializers without the capability are never checked.
    /// </summary>
    public long? MaxInboundDecodedElements
    {
        get => _maxInboundDecodedElements;
        init => _maxInboundDecodedElements = RpcPeerOptionGuards.RequirePositiveOrNull(
            value,
            nameof(MaxInboundDecodedElements),
            "Maximum inbound decoded elements must be greater than zero.");
    }

    /// <summary>
    /// Maximum protocol violations accepted from the remote peer per second (malformed or rejected frames,
    /// cancels for unknown requests, unsolicited responses, frames for unknown streams). Past it the read
    /// loop fails, so the peer disconnects as on a read error (raising <see cref="RpcPeer.Disconnected"/>).
    /// <see langword="null"/> (the default) only reports violations through <see cref="RpcPeer.ProtocolError"/>.
    /// </summary>
    public int? MaxProtocolErrorsPerSecond
    {
        get => _maxProtocolErrorsPerSecond;
        init => _maxProtocolErrorsPerSecond = RpcPeerOptionGuards.RequirePositiveOrNull(
            value,
            nameof(MaxProtocolErrorsPerSecond),
            "Maximum protocol errors per second must be greater than zero.");
    }
}
