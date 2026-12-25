using System.Collections.Concurrent;
using DotBoxD.Services.Buffers;
using DotBoxD.Services.Diagnostics;
using DotBoxD.Services.Exceptions;
using DotBoxD.Services.Peer;
using DotBoxD.Services.Peer.Inbound;
using DotBoxD.Services.Serialization;
using DotBoxD.Services.Streaming.Budget;
using DotBoxD.Services.Transport;

namespace DotBoxD.Services.Streaming.Core;

internal sealed partial class RpcStreamManager
{
    public const int WindowSize = 4;
    private readonly ConcurrentDictionary<int, RpcStreamReceiver> _receivers = new();
    private readonly ConcurrentDictionary<int, byte> _canceledOutbound = new();
    private readonly RpcCanceledInboundStreams _canceledInbound = new();
    // A terminal frame and local cancellation must agree on receiver state and the
    // cancellation tombstone in one critical section, regardless of which arrives first.
    internal object InboundGate { get; } = new();
    private readonly ConcurrentDictionary<int, int> _pendingCredits = new();
    private readonly ConcurrentDictionary<int, byte> _reservedOutbound = new();
    private readonly ConcurrentDictionary<int, RpcStreamSendState> _senders = new();
    private readonly RpcStreamFrameSender _frameSender;
    private readonly ISerializer _serializer;
    private readonly Func<Exception, RpcErrorInfo?>? _exceptionTransformer;
    private readonly int _maxInboundStreamsPerPeer;
    private readonly IPayloadElementBudget? _itemElementBudget;
    private readonly long _maxItemElements;
    private readonly RpcInboundStreamBudget? _budget;
    // Per ended outbound stream: credit returned before its terminal frame arrived (never more frames than the credit
    // window) and one cancel. The cap lets many streams end together without letting the allowance grow unbounded.
    private readonly RpcLateFrameAllowance _lateControl = new(WindowSize + 1, 1024 * (WindowSize + 1));
    private int _outboundStreamIdCounter;
    private int _activeInboundCount;
    public RpcStreamManager(
        ISerializer serializer,
        Func<ReadOnlyMemory<byte>, CancellationToken, Task> sendAsync,
        Func<Exception, RpcErrorInfo?>? exceptionTransformer,
        Func<PooledBufferWriter, CancellationToken, ValueTask>? sendFrameAsync = null,
        int maxInboundStreamsPerPeer = 1024,
        long? maxInboundItemElements = null,
        long? maxInboundStreamBufferedBytes = null)
        : this(
            serializer,
            new RpcStreamFrameSender(sendAsync, sendFrameAsync),
            exceptionTransformer,
            maxInboundStreamsPerPeer,
            maxInboundItemElements,
            maxInboundStreamBufferedBytes)
    {
    }

    public RpcStreamManager(
        ISerializer serializer,
        Func<ReadOnlyMemory<byte>, CancellationToken, Task> sendAsync,
        Func<Exception, RpcErrorInfo?>? exceptionTransformer,
        ValidatedOwnedFrameSender sendFrameSender,
        int maxInboundStreamsPerPeer = 1024,
        long? maxInboundItemElements = null,
        long? maxInboundStreamBufferedBytes = null)
        : this(
            serializer,
            new RpcStreamFrameSender(sendAsync, sendFrameSender),
            exceptionTransformer,
            maxInboundStreamsPerPeer,
            maxInboundItemElements,
            maxInboundStreamBufferedBytes)
    {
    }

    private RpcStreamManager(
        ISerializer serializer,
        RpcStreamFrameSender frameSender,
        Func<Exception, RpcErrorInfo?>? exceptionTransformer,
        int maxInboundStreamsPerPeer,
        long? maxInboundItemElements,
        long? maxInboundStreamBufferedBytes)
    {
        if (maxInboundStreamsPerPeer <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(maxInboundStreamsPerPeer),
                maxInboundStreamsPerPeer,
                "Maximum inbound streams per peer must be greater than zero.");
        }

        _serializer = serializer;
        _frameSender = frameSender;
        _exceptionTransformer = exceptionTransformer;
        _maxInboundStreamsPerPeer = maxInboundStreamsPerPeer;
        if (maxInboundItemElements is { } maxElements && serializer is IPayloadElementBudget budget)
        {
            _itemElementBudget = budget;
            _maxItemElements = maxElements;
        }

        if (maxInboundStreamBufferedBytes is { } maxBufferedBytes)
        {
            _budget = new RpcInboundStreamBudget(maxBufferedBytes, maxInboundStreamsPerPeer);
        }
    }

    internal static RpcStreamManager ForPeer(ISerializer serializer, RpcPeerSender sender, RpcPeerOptions options) =>
        sender.ValidatedFrameSender is { } validatedFrameSender
            ? new RpcStreamManager(
                serializer,
                sender.SendAsync,
                options.ExceptionTransformer,
                validatedFrameSender,
                options.MaxInboundStreamsPerPeer,
                options.MaxInboundDecodedElements,
                options.MaxInboundStreamBufferedBytes)
            : new RpcStreamManager(
                serializer,
                sender.SendAsync,
                options.ExceptionTransformer,
                sender.SendFrameValueAsync,
                options.MaxInboundStreamsPerPeer,
                options.MaxInboundDecodedElements,
                options.MaxInboundStreamBufferedBytes);

    internal int InboundReceiverCount => Volatile.Read(ref _activeInboundCount);
    internal int OutboundSenderCount => _senders.Count;
    internal int PendingCreditCount => _pendingCredits.Count;
    internal long InboundStreamReservedBytes => _budget?.ReservedBytes ?? 0;
    internal int InboundStreamQueuedAccountCount => _budget?.QueuedAccountCount ?? 0;
    internal int CanceledInboundCount => _canceledInbound.Count;
    internal int CanceledInboundTrackingCount => _canceledInbound.TrackingCount;
    internal int OutboundStreamIdCounterForTest { set => Volatile.Write(ref _outboundStreamIdCounter, value); }
    internal void DecrementActiveInbound() => Interlocked.Decrement(ref _activeInboundCount);

    /// <summary>
    /// True when a credit or cancel frame for an unknown outbound stream id may be one a well-behaved remote sent
    /// before it saw the stream end (see <see cref="RpcLateFrameAllowance"/>); false makes it a violation.
    /// </summary>
    internal bool TryForgiveLateControlFrame() => _lateControl.TryConsume();
    internal Action<int, RpcStreamReceiver>? AfterInboundReceiverObservedForTest { get; set; }
    internal Action<int>? AfterReservedOutboundCreditObservedForTest { get; set; }
    internal Action<int>? AfterOutboundSenderMissForTest { get; set; }
    public void Stop()
    {
        var receivers = new List<RpcStreamReceiver>();
        lock (InboundGate)
        {
            _canceledInbound.Clear();
            foreach (var pair in _receivers)
            {
                try
                {
                    _canceledInbound.Add(pair.Key);
                }
                catch (Exception ex)
                {
                    RpcDiagnostics.Report("Stopped inbound stream tracking failed", ex);
                }
                if (_receivers.TryRemove(pair.Key, out var receiver))
                {
                    receivers.Add(receiver);
                }
            }
        }
        foreach (var receiver in receivers)
        {
            receiver.Abort(new ServiceConnectionException("Connection closed."));
        }
        foreach (var pair in _senders)
        {
            RemoveOutbound(pair.Value, disposeInBackground: true);
        }
        _pendingCredits.Clear();
        _reservedOutbound.Clear();
        _canceledOutbound.Clear();
    }
}
