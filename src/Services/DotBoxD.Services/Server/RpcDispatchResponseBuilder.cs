using System.Collections.Frozen;
using DotBoxD.Capabilities;
using DotBoxD.Services.Buffers;
using DotBoxD.Services.Diagnostics;
using DotBoxD.Services.Exceptions;
using DotBoxD.Services.Peer;
using DotBoxD.Services.Protocol;
using DotBoxD.Services.Serialization;
using DotBoxD.Services.Streaming.Remote;

namespace DotBoxD.Services.Server;

internal sealed class RpcDispatchResponseBuilder
{
    private readonly ISerializer _serializer;
    private readonly IReadOnlyDictionary<string, IServiceDispatcher> _dispatchers;
    private readonly Func<Exception, RpcErrorInfo?>? _exceptionTransformer;
    private readonly RpcCapabilityAuthorization? _capabilityAuthorization;
    private FrozenDictionary<string, IServiceDispatcher>? _frozenDispatchers;

    public RpcDispatchResponseBuilder(
        ISerializer serializer,
        IReadOnlyDictionary<string, IServiceDispatcher> dispatchers,
        Func<Exception, RpcErrorInfo?>? exceptionTransformer = null,
        CapabilitySession? capabilitySession = null,
        Func<CapabilitySession, string, string, string?, CapabilityDecision>? capabilityAuthorizer = null,
        CapabilityPolicy? capabilityPolicy = null,
        Func<string, string, string?, string?>? capabilityResolver = null,
        ICapabilityAuditSink? capabilityAudit = null)
    {
        _serializer = serializer;
        _dispatchers = dispatchers;
        _exceptionTransformer = exceptionTransformer;
        _capabilityAuthorization = capabilityResolver is not null || capabilitySession is not null || capabilityPolicy is not null || capabilityAuthorizer is not null
            ? new RpcCapabilityAuthorization(capabilitySession, capabilityPolicy, capabilityResolver, capabilityAuthorizer, capabilityAudit)
            : null;
    }

    public void FreezeDispatchers()
    {
        if (_frozenDispatchers is null)
        {
            _frozenDispatchers = _dispatchers.ToFrozenDictionary(StringComparer.Ordinal);
        }
    }

    public bool RequiresStreamingContext(RpcRequest request)
    {
        if (!TryResolveDispatcher(request, out var dispatcher))
        {
            return false;
        }

        return dispatcher is not INonStreamingServiceDispatcher;
    }

    public bool TryResolveDispatcher(RpcRequest request, out IServiceDispatcher dispatcher)
    {
        dispatcher = null!;
        return !string.IsNullOrEmpty(request.ServiceName) &&
            TryGetDispatcher(request.ServiceName, out dispatcher);
    }

    public ValueTask<RpcDispatchResult> BuildAsync(
        RpcRequest request,
        int messageId,
        ReadOnlyMemory<byte> payload,
        IInstanceRegistry registry,
        RpcStreamingContext streaming,
        CancellationToken ct)
    {
        var dispatcher = TryResolveDispatcher(request, out var resolved)
            ? resolved
            : null;
        return BuildAsync(request, messageId, payload, registry, streaming, dispatcher, ct);
    }

    public async ValueTask<RpcDispatchResult> BuildAsync(
        RpcRequest request,
        int messageId,
        ReadOnlyMemory<byte> payload,
        IInstanceRegistry registry,
        RpcStreamingContext streaming,
        IServiceDispatcher? dispatcher,
        CancellationToken ct,
        CancellationTokenSource? requestCancellation = null)
    {
        using var telemetry = RpcTelemetry.StartServerRequest();

        try
        {
            ct.ThrowIfCancellationRequested();
        }
        catch (OperationCanceledException ex)
        {
            telemetry.MarkFailed(ex);
            await streaming.AbandonResponseAsync().ConfigureAwait(false);
            throw;
        }

        // request.ServiceName is remote-supplied and can deserialize to null from a hostile/malformed
        // envelope (MessagePack nil). Guard before the dictionary lookup so that malformed input is
        // reported as ServiceNotFound instead of escaping as an internal lookup error.
        if (dispatcher is null)
        {
            await streaming.AbandonResponseAsync().ConfigureAwait(false);
            var error = RpcErrors.ServiceNotFound();
            telemetry.MarkFailed(new ServiceNotFoundException(error.Message));
            return new RpcDispatchResult(BuildErrorFrame(messageId, error), stream: null);
        }

        var dispatchRegistry = AdmitCapability(request, dispatcher, registry, requestCancellation);
        if (dispatchRegistry is null)
        {
            await streaming.AbandonResponseAsync().ConfigureAwait(false);
            return new RpcDispatchResult(
                BuildErrorFrame(messageId, RpcErrors.CapabilityDenied()),
                stream: null);
        }

        var writer = MessageFramer.RentFrameWriter();
        int envelopeLength;

        try
        {
            MessageFramer.WriteFramePrefix(writer, messageId, MessageType.Response);
            var envelopeStart = writer.WrittenCount;
            _serializer.Serialize(writer, new RpcResponse { MessageId = messageId, IsSuccess = true });
            envelopeLength = writer.WrittenCount - envelopeStart;
            ct.ThrowIfCancellationRequested();

            await DispatchAsync(
                dispatcher,
                request,
                payload,
                dispatchRegistry,
                writer,
                streaming,
                ct).ConfigureAwait(false);
            ct.ThrowIfCancellationRequested();
            telemetry.SetResolvedOperation(dispatcher.ServiceName, request.MethodName);
            streaming.EnsureAllDeclaredInboundStreamsClaimed();
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            telemetry.MarkFailed(new OperationCanceledException("RPC dispatch was cancelled."));
            writer?.Dispose();
            await streaming.AbandonResponseAsync().ConfigureAwait(false);
            throw;
        }
        catch (Exception ex) when (ct.IsCancellationRequested)
        {
            var canceled = new OperationCanceledException("RPC dispatch was cancelled.", ex, ct);
            telemetry.MarkFailed(canceled);
            writer?.Dispose();
            await streaming.AbandonResponseAsync().ConfigureAwait(false);
            throw canceled;
        }
        catch (ServiceProtocolException ex)
        {
            telemetry.MarkFailed(ex);
            writer?.Dispose();
            await streaming.AbandonResponseAsync().ConfigureAwait(false);
            return new RpcDispatchResult(
                BuildErrorFrame(messageId, RpcErrors.Protocol(ex.Message)),
                stream: null);
        }
        catch (Exception ex)
        {
            telemetry.MarkFailed(ex);
            writer?.Dispose();
            await streaming.AbandonResponseAsync().ConfigureAwait(false);
            return new RpcDispatchResult(
                BuildErrorFrame(messageId, RpcErrors.FromException(ex, _exceptionTransformer)),
                stream: null);
        }

        var stream = streaming.CompleteDispatch();
        if (stream is not null)
        {
            try
            {
                var response = new RpcResponse
                {
                    MessageId = messageId,
                    IsSuccess = true,
                    Stream = stream.Handle,
                };
                writer.Rewind(MessageFramer.HeaderSize + MessageFramer.EnvelopeLengthSize);
                var responseEnvelopeStart = writer.WrittenCount;
                _serializer.Serialize(writer, response);
                ct.ThrowIfCancellationRequested();
                var responseEnvelopeLength = writer.WrittenCount - responseEnvelopeStart;
                MessageFramer.CompleteFrame(writer, responseEnvelopeLength);
                return new RpcDispatchResult(writer, stream);
            }
            catch (Exception ex)
            {
                telemetry.MarkFailed(ex);
                writer.Dispose();
                await streaming.AbandonResponseAsync().ConfigureAwait(false);
                throw;
            }
        }

        MessageFramer.CompleteFrame(writer, envelopeLength);
        return new RpcDispatchResult(writer, stream: null);
    }

    private IInstanceRegistry? AdmitCapability(
        RpcRequest request,
        IServiceDispatcher dispatcher,
        IInstanceRegistry registry,
        CancellationTokenSource? requestCancellation)
        => _capabilityAuthorization is null
            ? registry
            : _capabilityAuthorization.Admit(request, dispatcher, registry, requestCancellation);

    public Payload BuildProtocolErrorFrame(int messageId, string errorMessage) =>
        BuildErrorFrame(messageId, RpcErrors.Protocol(errorMessage));

    public Payload BuildErrorFrame(int messageId, RpcError error) =>
        MessageFramer.FrameMessage(
            _serializer,
            messageId,
            MessageType.Error,
            new RpcResponse
            {
                MessageId = messageId,
                IsSuccess = false,
                ErrorMessage = error.Message,
                ErrorType = error.Type,
            },
            ReadOnlySpan<byte>.Empty);

    private bool TryGetDispatcher(string serviceName, out IServiceDispatcher dispatcher)
    {
        var frozenDispatchers = _frozenDispatchers;
        if (frozenDispatchers is not null)
        {
            return frozenDispatchers.TryGetValue(serviceName, out dispatcher!);
        }

        return _dispatchers.TryGetValue(serviceName, out dispatcher!);
    }

    private Task DispatchAsync(
        IServiceDispatcher dispatcher,
        RpcRequest request,
        ReadOnlyMemory<byte> payload,
        IInstanceRegistry registry,
        PooledBufferWriter writer,
        RpcStreamingContext streaming,
        CancellationToken ct)
    {
        if (dispatcher is INonStreamingServiceDispatcher)
        {
            return request.InstanceId is null
                ? dispatcher.DispatchAsync(request.MethodName, payload, _serializer, registry, writer, ct)
                : dispatcher.DispatchOnInstanceAsync(
                    request.InstanceId,
                    request.MethodName,
                    payload,
                    _serializer,
                    registry,
                    writer,
                    ct);
        }

        return request.InstanceId is null
            ? dispatcher.DispatchAsync(request.MethodName, payload, _serializer, registry, writer, streaming, ct)
            : dispatcher.DispatchOnInstanceAsync(
                request.InstanceId,
                request.MethodName,
                payload,
                _serializer,
                registry,
                writer,
                streaming,
                ct);
    }
}
