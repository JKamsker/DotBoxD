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
    private long? _maxInboundStreamBufferedBytes;
    private int? _maxPendingOutboundFrames;

    private void CopyUntrustedPeerLimits(RpcPeerOptions source)
    {
        _maxPendingOutboundFrames = source._maxPendingOutboundFrames;
        _inboundDrainTimeout = source._inboundDrainTimeout;
        _maxInboundDecodedElements = source._maxInboundDecodedElements;
        _maxProtocolErrorsPerSecond = source._maxProtocolErrorsPerSecond;
        _maxInboundStreamBufferedBytes = source._maxInboundStreamBufferedBytes;
    }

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
    /// Maximum active inbound stream receivers held by this peer. This bounds per-peer receiver state
    /// before stream registration allocates receiver objects, and with <see cref="MaxInboundStreamBufferedBytes"/> set,
    /// how far past that bound waiting readers can take the stream budget.
    /// </summary>
    public int MaxInboundStreamsPerPeer
    {
        get => _maxInboundStreamsPerPeer;
        init => _maxInboundStreamsPerPeer = RpcPeerOptionGuards.RequirePositive(
            value,
            nameof(MaxInboundStreamsPerPeer),
            "Maximum inbound streams per peer must be greater than zero.");
    }

    /// <summary>
    /// Bound on inbound stream data (request stream arguments and response streams of outbound calls) this peer
    /// holds for the remote side: chunks buffered but not yet consumed, plus credit granted for chunks still to
    /// arrive. Stream credit counts chunks, not bytes, so each granted credit reserves one maximum-size frame
    /// (<see cref="Protocol.MessageFramer.MaxMessageSize"/>, 16 MiB) until its chunk arrives; the chunk's actual frame
    /// size then stays reserved until it is consumed or its request ends. At the bound, credit is withheld —
    /// backpressure, never dropped data. Read-ahead credit (filling a stream's window before its reader asks) is
    /// granted only within this bound. A reader waiting on an empty stream with no credit in flight is still granted
    /// one frame beyond it, so streams whose sender sits on its credit, or whose data is not read yet, slow other
    /// streams to one chunk at a time but cannot stall them. The hard ceiling is therefore this bound plus one
    /// maximum-size frame per stream the peer may have open: <c>MaxInboundStreamBufferedBytes +</c>
    /// <see cref="MaxInboundStreamsPerPeer"/> <c>× 16 MiB</c> (64 MiB + 16 × 16 MiB = 320 MiB for the plugin
    /// profile). With a bound set, a request's streams also get no credit until its handler claims them, so requests
    /// waiting in the inbound queue cannot pin stream memory; data sent without credit is dropped (aborting the
    /// stream) and counts toward <see cref="MaxProtocolErrorsPerSecond"/>; and when a request ends, whatever its
    /// streams still hold is released even if the handler never disposed a stream it read only partly. Leave room
    /// for the read-ahead you want (each credit reserves a maximum-size frame). <see langword="null"/> (the default)
    /// disables the bound: every stream gets its full credit window at registration, as earlier releases did, which
    /// lets a remote peer pin up to <see cref="MaxInboundStreamsPerPeer"/> × 4 maximum-size frames.
    /// </summary>
    public long? MaxInboundStreamBufferedBytes
    {
        get => _maxInboundStreamBufferedBytes;
        init => _maxInboundStreamBufferedBytes = RpcPeerOptionGuards.RequirePositiveOrNull(
            value,
            nameof(MaxInboundStreamBufferedBytes),
            "Maximum inbound stream buffered bytes must be greater than zero.");
    }

    /// <summary>
    /// Maximum frames this peer may have waiting to be written to the remote side at once: requests, responses and
    /// stream control frames whose send has started but not finished. A remote peer that stops reading its end of
    /// the connection blocks the write in progress, and every later send waits behind it, each holding its frame.
    /// Frames this peer owes the remote side by protocol (credit, cancels, responses) are sent whether or not anyone
    /// awaits them, so the remote side can make that backlog grow for as long as it likes. Past this limit the
    /// connection is treated as dead: the send fails with a <see cref="Exceptions.ServiceConnectionException"/> and
    /// the peer is closed (raising <see cref="RpcPeer.Disconnected"/>), which releases everything that was waiting.
    /// Size it above the most sends your own code has in flight at once. <see langword="null"/> (the default) leaves
    /// the backlog unbounded, as earlier releases did.
    /// </summary>
    public int? MaxPendingOutboundFrames
    {
        get => _maxPendingOutboundFrames;
        init => _maxPendingOutboundFrames = RpcPeerOptionGuards.RequirePositiveOrNull(
            value,
            nameof(MaxPendingOutboundFrames),
            "Maximum pending outbound frames must be greater than zero.");
    }

    /// <summary>
    /// Maximum protocol violations accepted from the remote peer per second (malformed or rejected frames,
    /// cancels for unknown requests, unsolicited responses, frames for unknown streams). Frames that can have crossed
    /// this side ending the exchange do not count: the late response of a call it canceled or timed out, the late cancel
    /// of a request it answered, and a few credit and cancel frames per outbound stream that ended. Past it the read loop fails, so the peer disconnects as on a read error (raising <see cref="RpcPeer.Disconnected"/>).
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
        ValidateSerializer(serializer, "options");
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

    // Checks the limits that depend only on the serializer; RpcHost.Listen runs it up front for shared options.
    internal void ValidateSerializer(ISerializer serializer, string paramName)
    {
        // A budget the serializer cannot measure would silently not be enforced; refuse instead of running unbounded.
        if (_maxInboundDecodedElements is not null && serializer is not IPayloadElementBudget)
        {
            throw new ArgumentException(
                "MaxInboundDecodedElements is set, but the serializer does not implement IPayloadElementBudget.",
                paramName);
        }
    }
}
