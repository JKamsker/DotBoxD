namespace DotBoxD.Services.Diagnostics;

/// <summary>
/// DotBoxD-defined remote error type names.
/// </summary>
public static class RpcErrorTypes
{
    /// <summary>Remote type name used when an internal service failure is hidden from the caller.</summary>
    public const string InternalError = "RpcInternalError";

    /// <summary>Remote type name used when a peer rejects all inbound calls by configuration.</summary>
    public const string InboundRejected = "RpcInboundRejected";

    /// <summary>Remote type name used when an optional capability authorizer denies an inbound call.</summary>
    public const string CapabilityDenied = "RpcCapabilityDenied";

    /// <summary>Remote type name used when the requested service is not registered.</summary>
    public const string ServiceNotFound = "RpcServiceNotFound";

    /// <summary>Remote type name used when the requested method is not found on the service.</summary>
    public const string MethodNotFound = "RpcMethodNotFound";

    /// <summary>Remote type name used when a sub-service instance is missing or has expired.</summary>
    public const string InstanceNotFound = "RpcInstanceNotFound";

    /// <summary>Remote type name used when the peer drops an inbound call because its queue is full.</summary>
    public const string QueueFull = "RpcQueueFull";

    /// <summary>Remote type name used when a call is dropped because the peer's response stream limit is reached.</summary>
    public const string ResponseStreamLimit = "RpcResponseStreamLimit";

    /// <summary>Remote type name used when a protocol-level error is detected.</summary>
    public const string ProtocolError = "RpcProtocolError";
}
