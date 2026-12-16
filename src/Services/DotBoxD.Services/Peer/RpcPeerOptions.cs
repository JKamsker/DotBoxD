using DotBoxD.Services.Diagnostics;
using DotBoxD.Services.Server;
using DotBoxD.Services.Transport;
using DotBoxD.Capabilities;

namespace DotBoxD.Services.Peer;

/// <summary>
/// Options for <see cref="RpcPeer"/> and <see cref="RpcHost"/>.
/// </summary>
public sealed class RpcPeerOptions
{
    public const int DefaultInboundQueueCapacity = 1024;
    public const int DefaultMaxPendingRequests = 4096;
    public const int DefaultMaxConcurrentInboundDispatch = 1;
    public const int DefaultMaxInboundStreamsPerRequest = 32;
    public const int DefaultMaxInboundStreamsPerPeer = 1024;
    public const int DefaultMaxResponseStreamsPerPeer = 1024;
    public const int DefaultMaxAcceptedPeers = 1024;

    /// <summary>Default <see cref="MaxInboundBytes"/>: 64 MiB of in-flight inbound frames per peer.</summary>
    public const long DefaultMaxInboundBytes = 64L * 1024 * 1024;

    private int? _inboundQueueCapacity = DefaultInboundQueueCapacity;
    private int _maxPendingRequests = DefaultMaxPendingRequests;
    private int _maxConcurrentInboundDispatch = DefaultMaxConcurrentInboundDispatch;
    private int _maxInboundStreamsPerRequest = DefaultMaxInboundStreamsPerRequest;
    private int _maxInboundStreamsPerPeer = DefaultMaxInboundStreamsPerPeer;
    private int _maxResponseStreamsPerPeer = DefaultMaxResponseStreamsPerPeer;
    private int? _maxAcceptedPeers = DefaultMaxAcceptedPeers;
    private long? _maxInboundBytes = DefaultMaxInboundBytes;
    private QueueFullMode _queueFullMode = QueueFullMode.Wait;
    private TimeSpan _requestTimeout = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Default per-call timeout for proxies created by this peer. Must be a positive
    /// <see cref="TimeSpan"/> (at most <see cref="int.MaxValue"/> milliseconds) or
    /// <see cref="Timeout.InfiniteTimeSpan"/> to disable the timeout.
    /// </summary>
    /// <remarks>
    /// The timeout covers the whole outbound call: sending the request frame and waiting for its
    /// response. A call whose send is still blocked (for example by transport backpressure or a full
    /// send queue) when the timeout elapses fails with the same <c>ServiceTimeoutException</c> as a
    /// late response. The blocked send is not cancelled, because interrupting a partially written
    /// frame would close the connection; it keeps the call's <see cref="MaxPendingRequests"/> slot
    /// until it finishes, and if it later writes the request, a cancel frame follows it. Cancelling the
    /// caller's token ends a call with a blocked send the same way, with or without a finite timeout.
    /// </remarks>
    public TimeSpan RequestTimeout
    {
        get => _requestTimeout;
        init
        {
            if (value != Timeout.InfiniteTimeSpan &&
                (value <= TimeSpan.Zero || value.TotalMilliseconds > int.MaxValue))
            {
                throw new ArgumentOutOfRangeException(
                    nameof(RequestTimeout),
                    value,
                    "Request timeout must be positive (at most int.MaxValue ms) or Timeout.InfiniteTimeSpan.");
            }

            _requestTimeout = value;
        }
    }

    /// <summary>
    /// Optional service provider for dispatcher factories that resolve dependencies.
    /// </summary>
    public IServiceProvider? ServiceProvider { get; init; }

    public ICapabilityAuditSink? CapabilityAudit { get; init; }
    /// <summary>Authenticated session used by inbound capability authorization.</summary>
    public CapabilitySession? InboundCapabilitySession { get; init; }
    /// <summary>Host-owned policy for inbound calls and outbound rpc.callback grants.</summary>
    public CapabilityPolicy? InboundCapabilityPolicy { get; init; }
    /// <summary>Maps inbound service metadata to a capability id, or null to deny.</summary>
    public Func<string, string, string?, string?>? InboundCapabilityResolver { get; init; }
    /// <summary>
    /// Optional fail-closed authorization hook for inbound service calls. The callback receives the
    /// authenticated session, service name, method name, and instance id. It runs before dispatch,
    /// so denied calls cannot invoke handlers or acquire nested service handles.
    /// </summary>
    public Func<CapabilitySession, string, string, string?, CapabilityDecision>? InboundCapabilityAuthorizer { get; init; }

    /// <summary>
    /// Optional hook, invoked on the side that runs the service, that turns an exception thrown by a
    /// handler into the error returned to the caller. Return an <see cref="RpcErrorInfo"/> to surface
    /// that message and type to the caller, or <see langword="null"/> to keep the default opaque
    /// "Internal error." response for that exception.
    /// <para>
    /// When this is <see langword="null"/> (the default) every handler exception is reported opaquely
    /// so internal failure detail is never leaked. Framework protocol errors (service, method, and
    /// instance not found) keep their own typed mapping and are not routed through this hook.
    /// </para>
    /// <para>
    /// Exposing exception detail can leak sensitive information, so this is opt-in — only enable it
    /// for trusted peers, or map exceptions to safe, caller-facing messages. The shortcut
    /// <c>ExceptionTransformer = ex =&gt; RpcErrorInfo.FromException(ex)</c> exposes every exception's
    /// message and type. The hook may be invoked concurrently when
    /// <see cref="MaxConcurrentInboundDispatch"/> is greater than one, so keep it thread-safe.
    /// </para>
    /// </summary>
    public Func<Exception, RpcErrorInfo?>? ExceptionTransformer { get; init; }

    /// <summary>
    /// When <see langword="true"/>, inbound request frames are answered with an explicit
    /// "this peer does not accept inbound calls" error rather than a "service not found"
    /// error. Use it to make a get-only ("client") peer's one-directional intent explicit.
    /// This is not an authentication or authorization boundary.
    /// </summary>
    public bool RejectInboundCalls { get; init; }

    /// <summary>
    /// When <see langword="true"/>, non-streaming inbound calls do not allocate per-request
    /// cancellation state. The handler receives <see cref="CancellationToken.None"/> and inbound
    /// Cancel frames for those calls are ignored. Streaming calls still allocate cancellation state so
    /// stream cleanup and response-stream teardown remain cancellable.
    /// </summary>
    /// <remarks>
    /// This is a low-allocation option for trusted peers and handlers whose work is short or bounded
    /// elsewhere. Peer shutdown waits for those handlers instead of interrupting them. Leave it
    /// disabled when callers must be able to stop in-flight handlers with a Cancel frame or when
    /// handlers depend on the supplied cancellation token.
    /// </remarks>
    public bool DisableInboundRequestCancellation { get; init; }

    /// <summary>
    /// When <see langword="true"/>, generated unary <see cref="ValueTask"/> and
    /// <see cref="ValueTask{TResult}"/> proxy calls may use a pooled rather than task-backed response.
    /// </summary>
    /// <remarks>
    /// Finite <see cref="RequestTimeout"/> values and cancellable caller tokens are supported.
    /// Continuations run away from the peer read loop, and returned value tasks follow normal
    /// single-consumption rules; enable it only when every returned value task on the measured hot path
    /// is awaited exactly once.
    /// </remarks>
    public bool EnableLowAllocationValueTaskInvocations { get; init; }

    /// <summary>
    /// Maximum queued inbound requests. The default applies bounded read-side backpressure. Null
    /// dispatches inbound requests immediately, does not cap concurrent dispatch work, and should
    /// only be used with trusted peers or externally bounded transports. In wait mode, request
    /// admission waits for bounded dispatch queue space.
    /// </summary>
    /// <remarks>
    /// A peer demuxes responses, cancels, and inbound requests over a single read loop. In
    /// <see cref="QueueFullMode.Wait"/> mode that loop parks when the request queue is full,
    /// which also pauses reading responses to this peer's own outbound calls. For a bidirectional
    /// peer whose inbound handlers call back into the same peer, size this capacity above the
    /// maximum number of inbound requests that can arrive ahead of those callbacks' responses, or
    /// use <see langword="null"/> (unbounded) or <see cref="QueueFullMode.DropIncoming"/>;
    /// otherwise an under-sized Wait queue can stall a reentrant response until
    /// <see cref="RequestTimeout"/>.
    /// </remarks>
    public int? InboundQueueCapacity
    {
        get => _inboundQueueCapacity;
        init
        {
            if (value is <= 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(InboundQueueCapacity),
                    value,
                    "Inbound queue capacity must be greater than zero.");
            }

            _inboundQueueCapacity = value;
        }
    }

    /// <summary>Maximum concurrent outbound calls waiting for responses.</summary>
    public int MaxPendingRequests
    {
        get => _maxPendingRequests;
        init => _maxPendingRequests = RequirePositive(
            value,
            nameof(MaxPendingRequests),
            "Maximum pending requests must be greater than zero.");
    }

    /// <summary>
    /// Maximum number of inbound requests dispatched concurrently when <see cref="InboundQueueCapacity"/>
    /// is set. The default of 1 dispatches serially per connection (preserving ordering and bounding
    /// work). Raise it for concurrent per-connection dispatch; total in-flight inbound work is then
    /// bounded by <see cref="InboundQueueCapacity"/> + this value. Ignored when
    /// <see cref="InboundQueueCapacity"/> is <see langword="null"/> (which dispatches immediately and
    /// does not cap concurrency).
    /// </summary>
    public int MaxConcurrentInboundDispatch
    {
        get => _maxConcurrentInboundDispatch;
        init => _maxConcurrentInboundDispatch = RequirePositive(
            value,
            nameof(MaxConcurrentInboundDispatch),
            "Maximum concurrent inbound dispatch must be greater than zero.");
    }

    /// <summary>
    /// Maximum inbound stream handles a single request may declare before dispatch. This bounds
    /// pre-handler stream validation and receiver setup work for untrusted peers.
    /// </summary>
    public int MaxInboundStreamsPerRequest
    {
        get => _maxInboundStreamsPerRequest;
        init => _maxInboundStreamsPerRequest = RequirePositive(
            value,
            nameof(MaxInboundStreamsPerRequest),
            "Maximum inbound streams per request must be greater than zero.");
    }

    /// <summary>
    /// Maximum active inbound stream receivers held by this peer. This bounds per-peer receiver state
    /// before stream registration allocates receiver objects.
    /// </summary>
    public int MaxInboundStreamsPerPeer
    {
        get => _maxInboundStreamsPerPeer;
        init => _maxInboundStreamsPerPeer = RequirePositive(
            value,
            nameof(MaxInboundStreamsPerPeer),
            "Maximum inbound streams per peer must be greater than zero.");
    }

    /// <summary>
    /// Maximum response streams this peer pumps to the remote peer at once. A response stream outlives
    /// its dispatch, so this bounds stream state a remote caller can hold open; a call whose response
    /// stream would exceed it fails with <see cref="RpcErrorTypes.ResponseStreamLimit"/>.
    /// </summary>
    public int MaxResponseStreamsPerPeer
    {
        get => _maxResponseStreamsPerPeer;
        init => _maxResponseStreamsPerPeer = RequirePositive(
            value,
            nameof(MaxResponseStreamsPerPeer),
            "Maximum response streams per peer must be greater than zero.");
    }

    /// <summary>
    /// Maximum accepted peers a host may keep active or in hand-off at once. The default bounds
    /// host-side peer state and read-loop work before request, frame, or transport limits apply.
    /// Set to <see langword="null"/> only when peer admission is bounded externally.
    /// </summary>
    public int? MaxAcceptedPeers
    {
        get => _maxAcceptedPeers;
        init
        {
            if (value is <= 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(MaxAcceptedPeers),
                    value,
                    "Maximum accepted peers must be greater than zero.");
            }

            _maxAcceptedPeers = value;
        }
    }

    /// <summary>
    /// Maximum total bytes of in-flight inbound request frames buffered for dispatch when
    /// <see cref="InboundQueueCapacity"/> is set. <see cref="InboundQueueCapacity"/> bounds frame
    /// <em>count</em> only, so it alone permits up to capacity × max-frame-size bytes (a hostile or
    /// overwhelming peer sending large frames can otherwise pin that much memory). This caps the peak
    /// independent of frame size; the default is 64 MiB. A frame larger than the budget is still
    /// admitted when no other inbound work is in flight, so one oversized request never deadlocks.
    /// Set to <see langword="null"/> to disable the byte bound (count-only). Ignored when
    /// <see cref="InboundQueueCapacity"/> is <see langword="null"/> (which does not buffer or bound).
    /// </summary>
    public long? MaxInboundBytes
    {
        get => _maxInboundBytes;
        init
        {
            if (value is <= 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(MaxInboundBytes),
                    value,
                    "Maximum inbound bytes must be greater than zero.");
            }

            _maxInboundBytes = value;
        }
    }

    /// <summary>Policy used when <see cref="InboundQueueCapacity"/> is set and the request queue is full.</summary>
    public QueueFullMode QueueFullMode
    {
        get => _queueFullMode;
        init
        {
            if (!Enum.IsDefined(typeof(QueueFullMode), value))
            {
                throw new ArgumentOutOfRangeException(
                    nameof(QueueFullMode),
                    value,
                    "Unknown queue full mode.");
            }

            _queueFullMode = value;
        }
    }

    private static int RequirePositive(int value, string paramName, string message)
        => value > 0 ? value : throw new ArgumentOutOfRangeException(paramName, value, message);
}
