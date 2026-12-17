using DotBoxD.Services.Serialization;
using DotBoxD.Services.Transport;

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
    /// Maximum collection elements (array items plus map keys and values, over all nesting levels) one payload
    /// decoded from the remote peer may declare: an inbound request's arguments, a response to an outbound call,
    /// or one item of an inbound <see cref="IAsyncEnumerable{T}"/> stream. Checked before the payload is decoded,
    /// using the serializer's <see cref="Serialization.IPayloadElementBudget"/>. An over-budget request is
    /// answered with a protocol error, an over-budget response fails its call with a
    /// <see cref="Exceptions.ServiceProtocolException"/>, and an over-budget stream item faults its stream; each
    /// counts toward <see cref="MaxProtocolErrorsPerSecond"/>. Wire-byte limits alone do not bound decoded size:
    /// one-byte elements let a frame expand into millions of objects. <see langword="null"/> (the default)
    /// disables the check. Creating a peer with a limit set and a serializer that does not implement the
    /// capability throws, so the limit is never silently unenforced.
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

    // Checks these options against the channel and serializer a peer is created with, returning the options to use.
    internal RpcPeerOptions ValidateFor(IRpcChannel channel, ISerializer serializer)
    {
        // A budget the serializer cannot measure would silently not be enforced; refuse instead of running unbounded.
        if (_maxInboundDecodedElements is not null && serializer is not IPayloadElementBudget)
        {
            throw new ArgumentException(
                "MaxInboundDecodedElements is set, but the serializer does not implement IPayloadElementBudget.",
                "options");
        }

        if (channel is not IAuthenticatedRpcChannel { AuthenticatedSession: { } authenticated })
        {
            return this;
        }

        if (InboundCapabilitySession is { } session && !Equals(authenticated, session))
        {
            throw new ArgumentException(
                "The peer options capability session differs from the session the channel was authenticated for.",
                "options");
        }

        // Authorization configured without a session would deny every call; use the session the channel proved.
        var authorizes = InboundCapabilityPolicy is not null || InboundCapabilityResolver is not null ||
            InboundCapabilityAuthorizer is not null;
        if (InboundCapabilitySession is not null || !authorizes)
        {
            return this;
        }

        var copy = (RpcPeerOptions)MemberwiseClone();
        copy._inboundCapabilitySession = authenticated;
        return copy;
    }
}
