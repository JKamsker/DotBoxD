using DotBoxD.Services.Buffers;
using DotBoxD.Capabilities;
using DotBoxD.Services.Diagnostics;
using DotBoxD.Services.Peer;
using DotBoxD.Services.Peer.Inbound;
using DotBoxD.Services.Protocol;
using DotBoxD.Services.Serialization;
using DotBoxD.Services.Streaming.Core;

namespace DotBoxD.Services.Server;

internal sealed partial class RpcPeerInboundDispatcher
{
    private readonly Dictionary<string, IServiceDispatcher> _dispatchers = new(StringComparer.Ordinal);
    private readonly RpcPeerActiveInboundRequests _activeInbound = new();
    // Ends writes that a request's own cancellation leaves alone. Never disposed: abandoned handlers may still use it.
    private readonly CancellationTokenSource _stopping = new();
    private readonly InstanceRegistry _registry = new();
    private readonly ISerializer _serializer;
    private readonly RpcPeerResponseBuilder _responseBuilder;
    private readonly RpcStreamManager _streams;
    private readonly Func<ReadOnlyMemory<byte>, CancellationToken, Task> _sendAsync;
    private readonly Func<PooledBufferWriter, CancellationToken, ValueTask>? _sendFrameAsync;
    private readonly Action<int, MessageType, string, Exception?> _protocolError;
    private readonly Action<RpcPeerInboundRequest, Exception> _dispatchError;
    private readonly Func<Exception, RpcErrorInfo?>? _exceptionTransformer;
    private readonly CapabilitySession? _capabilitySession;
    private readonly bool _disableInboundRequestCancellation;
    private readonly int _maxInboundStreamsPerRequest;
    private readonly int _maxResponseStreams;
    private readonly TimeSpan _inboundDrainTimeout;
    private readonly long? _maxInboundDecodedElements;
    private readonly RpcPeerInboundRequestQueue? _queue;
    private TaskCompletionSource<bool>? _activeRequestsDrained;
    private TaskCompletionSource<bool>? _activeStreamsDrained;
    private CancellationTokenRegistration _loopCancellation;
    private int _activeRequestCount;
    private int _activeStreamCount;
    private int _responseStreamCount;
    private int _dispatchersFrozen;
    private int _stopped;

    public RpcPeerInboundDispatcher(
        ISerializer serializer,
        RpcPeerOptions options,
        RpcStreamManager streams,
        Func<ReadOnlyMemory<byte>, CancellationToken, Task> sendAsync,
        Action<int, MessageType, string, Exception?> protocolError,
        Action<RpcPeerInboundRequest, Exception> dispatchError)
        : this(serializer, options, streams, sendAsync, sendFrameAsync: null, protocolError, dispatchError)
    {
    }

    public RpcPeerInboundDispatcher(
        ISerializer serializer,
        RpcPeerOptions options,
        RpcStreamManager streams,
        Func<ReadOnlyMemory<byte>, CancellationToken, Task> sendAsync,
        Func<PooledBufferWriter, CancellationToken, ValueTask>? sendFrameAsync,
        Action<int, MessageType, string, Exception?> protocolError,
        Action<RpcPeerInboundRequest, Exception> dispatchError)
    {
        _serializer = serializer;
        _responseBuilder = new RpcPeerResponseBuilder(
            serializer,
            _registry,
            _dispatchers,
            options.RejectInboundCalls,
            options.ExceptionTransformer,
            options.InboundCapabilitySession,
            options.InboundCapabilityAuthorizer,
            options.InboundCapabilityPolicy,
            options.InboundCapabilityResolver,
            options.CapabilityAudit);
        _streams = streams;
        _sendAsync = sendAsync;
        _sendFrameAsync = sendFrameAsync;
        _protocolError = protocolError;
        _dispatchError = dispatchError;
        _exceptionTransformer = options.ExceptionTransformer;
        _capabilitySession = options.InboundCapabilitySession;
        _disableInboundRequestCancellation = options.DisableInboundRequestCancellation;
        _maxInboundStreamsPerRequest = options.MaxInboundStreamsPerRequest;
        _maxResponseStreams = options.MaxResponseStreamsPerPeer;
        _inboundDrainTimeout = options.InboundDrainTimeout;
        _maxInboundDecodedElements = options.MaxInboundDecodedElements;
        if (options.InboundQueueCapacity is not { } capacity)
        {
            return;
        }
        _queue = new RpcPeerInboundRequestQueue(
            capacity,
            options.QueueFullMode,
            options.MaxConcurrentInboundDispatch,
            options.MaxInboundBytes,
            ProcessRequestAsync,
            inbound => ReleaseRequest(inbound));
    }

    public void Start(CancellationToken loopCt)
    {
        _responseBuilder.FreezeDispatchers();
        Volatile.Write(ref _dispatchersFrozen, 1);
        if (loopCt.CanBeCanceled)
        {
            _loopCancellation = loopCt.Register(
                static state => ((RpcPeerInboundDispatcher)state!).CancelInFlight(),
                this);
        }

        _queue?.Start(loopCt);
    }

    internal int ActiveInboundCount => _activeInbound.Count;

    public void AddDispatcher(IServiceDispatcher dispatcher)
    {
        if (Volatile.Read(ref _dispatchersFrozen) != 0)
        {
            throw new InvalidOperationException("Services must be added before the inbound dispatcher starts.");
        }

        if (_dispatchers.ContainsKey(dispatcher.ServiceName))
        {
            throw new InvalidOperationException($"Service '{dispatcher.ServiceName}' is already provided.");
        }

        _dispatchers.Add(dispatcher.ServiceName, dispatcher);
    }

    public bool Cancel(int messageId) => _activeInbound.Cancel(messageId);

    public async Task StopAsync()
    {
        if (Interlocked.Exchange(ref _stopped, 1) != 0)
        {
            return;
        }

        _loopCancellation.Dispose();
        CancelInFlight();

        var drain = DrainAsync();
        if (_inboundDrainTimeout == Timeout.InfiniteTimeSpan)
        {
            await drain.ConfigureAwait(false);
            return;
        }

        using (var delayCancellation = new CancellationTokenSource())
        {
            var delay = Task.Delay(_inboundDrainTimeout, delayCancellation.Token);
            if (await Task.WhenAny(drain, delay).ConfigureAwait(false) == drain)
            {
                delayCancellation.Cancel();
                await drain.ConfigureAwait(false);
            }
            else
            {
                // Handlers that ignore their (already cancelled) token are abandoned so teardown and the
                // Disconnected event are not held hostage. Their responses fail against the closed sender and
                // are swallowed by the tracked dispatch; instance cleanup still runs when the drain finishes.
                AbandonDrain(drain);
            }
        }
    }

    private void CancelInFlight()
    {
        try
        {
            _activeInbound.CancelAll();
        }
        finally
        {
            _stopping.Cancel();
        }
    }

    private static void AbandonDrain(Task drain)
    {
        RpcDiagnostics.Report(
            "Inbound handlers did not stop within the drain timeout and were abandoned",
            new TimeoutException("Inbound drain timed out."));
        _ = drain.ContinueWith(
            static completed => RpcDiagnostics.Report(
                "Abandoned inbound drain failed",
                completed.Exception!.GetBaseException()),
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
    }

    private async Task DrainAsync()
    {
        if (_queue is not null)
        {
            await _queue.StopAsync().ConfigureAwait(false);
        }

        await WaitForActiveRequestsAsync().ConfigureAwait(false);
        await WaitForActiveStreamsAsync().ConfigureAwait(false);

        await _registry.ReleaseAllAsync().ConfigureAwait(false);
    }

}
