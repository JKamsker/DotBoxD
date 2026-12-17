using DotBoxD.Services.Protocol;

namespace DotBoxD.Services.Server;

/// <summary>
/// Rejects a request whose declared inbound streams the resolved method cannot take, before any receiver is
/// registered or credit granted: otherwise an untrusted peer could attach streams to any call and fill their windows
/// while the call is queued or held. A request whose service does not resolve (unknown, not provided yet, or inbound
/// calls rejected) is not a violation: it is answered with the usual not-found error and its streams are never
/// registered or credited, so there is nothing to protect, and counting it would disconnect a peer for version skew or
/// a race with service registration (the streams are tombstoned instead, so their terminal frames are no violation
/// either; see <see cref="Streaming.Core.RpcStreamManager.CancelUnresolvedInboundAsync"/>).
/// </summary>
internal static class RpcInboundStreamShape
{
    public static bool TryValidate(
        IServiceDispatcher? dispatcher,
        string? methodName,
        RpcStreamHandle[]? streams,
        out string? protocolError)
    {
        protocolError = null;
        if (streams is null || streams.Length == 0 || dispatcher is null)
        {
            return true;
        }

        if (dispatcher is INonStreamingServiceDispatcher)
        {
            protocolError = $"Service '{dispatcher.ServiceName}' does not accept inbound streams.";
            return false;
        }

        return dispatcher is not IInboundStreamMetadataDispatcher metadata ||
            TryMatchMethod(metadata, dispatcher.ServiceName, methodName, streams, out protocolError);
    }

    private static bool TryMatchMethod(
        IInboundStreamMetadataDispatcher metadata,
        string serviceName,
        string? methodName,
        RpcStreamHandle[] streams,
        out string? protocolError)
    {
        if (methodName is null || !metadata.TryGetInboundStreamCounts(methodName, out var binary, out var items))
        {
            protocolError = $"Request declares inbound streams for an unknown method of service '{serviceName}'.";
            return false;
        }

        var declaredBinary = CountBinary(streams);
        var declaredItems = streams.Length - declaredBinary;
        if (declaredBinary == binary && declaredItems == items)
        {
            protocolError = null;
            return true;
        }

        protocolError =
            $"Request declares {declaredBinary} binary and {declaredItems} item inbound streams; the method takes {binary} and {items}.";
        return false;
    }

    // Handle kinds were already validated as Binary or Items.
    private static int CountBinary(RpcStreamHandle[] streams)
    {
        var count = 0;
        foreach (var stream in streams)
        {
            if (stream.Kind == RpcStreamKind.Binary)
            {
                count++;
            }
        }

        return count;
    }
}
