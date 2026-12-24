using DotBoxD.Services.Protocol;
using DotBoxD.Services.Server;
using DotBoxD.Services.Streaming.Remote;
using DotBoxD.Services.Transport;

namespace DotBoxD.Services.Peer.Inbound;

internal readonly struct RpcPeerInboundRequest
{
    public RpcPeerInboundRequest(
        RpcFrame frame,
        RpcRequest request,
        int messageId,
        ReadOnlyMemory<byte> body,
        CancellationTokenSource? requestCts,
        IServiceDispatcher? dispatcher,
        bool requiresStreamingContext,
        RpcRequestInboundStreams? inboundStreams = null,
        RpcGrantExpiry? grantExpiry = null)
    {
        Frame = frame;
        Request = request;
        MessageId = messageId;
        Body = body;
        RequestCts = requestCts;
        Dispatcher = dispatcher;
        RequiresStreamingContext = requiresStreamingContext;
        InboundStreams = inboundStreams;
        GrantExpiry = grantExpiry;
    }

    public RpcFrame Frame { get; }

    public RpcRequest Request { get; }

    public int MessageId { get; }

    public ReadOnlyMemory<byte> Body { get; }

    public CancellationTokenSource? RequestCts { get; }

    public IServiceDispatcher? Dispatcher { get; }

    public bool RequiresStreamingContext { get; }

    /// <summary>The request's registered inbound streams, retired when the request ends; null when it has none.</summary>
    public RpcRequestInboundStreams? InboundStreams { get; }

    /// <summary>Ends the request when its grant expires; null when the peer has no capability session.</summary>
    public RpcGrantExpiry? GrantExpiry { get; }

    public CancellationToken CancellationToken =>
        RequestCts?.Token ?? CancellationToken.None;

    /// <summary>The token for the response write (see <see cref="RpcGrantExpiry.WriteToken"/>).</summary>
    public CancellationToken WriteToken => GrantExpiry?.WriteToken ?? CancellationToken;

    public bool IsCancellationRequested =>
        RequestCts?.IsCancellationRequested == true;

    public RpcPeerInboundRequest MaterializePayloadFrame() =>
        new(
            Frame.MaterializePayloadOwner(),
            Request,
            MessageId,
            Body,
            RequestCts,
            Dispatcher,
            RequiresStreamingContext,
            InboundStreams,
            GrantExpiry);
}
