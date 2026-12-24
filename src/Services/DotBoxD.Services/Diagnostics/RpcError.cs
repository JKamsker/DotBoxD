using DotBoxD.Services.Exceptions;

namespace DotBoxD.Services.Diagnostics;

internal readonly record struct RpcError(string Message, string Type);

internal static class RpcErrors
{
    public const int MaxReflectedValueLength = 256;

    public static RpcError FromException(
        Exception exception,
        Func<Exception, RpcErrorInfo?>? transformer = null)
    {
        if (exception is RemoteServiceException remote)
        {
            var type = string.IsNullOrWhiteSpace(remote.RemoteExceptionType)
                ? RpcErrorTypes.InternalError
                : remote.RemoteExceptionType;
            return new RpcError(Truncate(remote.Message), Truncate(type));
        }

        if (exception is ServiceNotFoundException notFound)
        {
            // Map to a distinct error type so the caller can branch on service vs method vs instance,
            // and preserve the (truncated) message so logs read clearly. The text only echoes names
            // the caller already supplied, so it discloses nothing new. Framework not-found errors keep
            // this typed mapping and are not routed through the transformer.
            return new RpcError(Truncate(notFound.Message), NotFoundErrorType(notFound.Kind));
        }

        if (transformer is not null)
        {
            RpcErrorInfo? transformed;
            try
            {
                transformed = transformer(exception);
            }
            catch (Exception transformerError)
            {
                // A faulting transformer must never replace a handler error with an unhandled one:
                // fall back to the opaque default and surface the transformer fault to diagnostics.
                RpcDiagnostics.Report("Exception transformer failed", transformerError);
                transformed = null;
            }

            if (transformed is { } info)
            {
                if (string.IsNullOrWhiteSpace(info.Message))
                {
                    return new RpcError("Internal error.", RpcErrorTypes.InternalError);
                }

                return new RpcError(
                    Truncate(info.Message),
                    string.IsNullOrWhiteSpace(info.Type) ? RpcErrorTypes.InternalError : Truncate(info.Type));
            }
        }

        // Default: keep internal failure detail off the wire.
        return new RpcError("Internal error.", RpcErrorTypes.InternalError);
    }

    public static RpcError ServiceNotFound() =>
        new(
            "Service not found.",
            RpcErrorTypes.ServiceNotFound);

    public static RpcError CapabilityDenied() =>
        new(
            "Capability denied.",
            RpcErrorTypes.CapabilityDenied);

    public static RpcError QueueFull() =>
        new(
            "Inbound request queue is full; the call was dropped.",
            RpcErrorTypes.QueueFull);

    public static RpcError ResponseStreamLimit() =>
        new(
            "Response stream limit reached; the call was dropped.",
            RpcErrorTypes.ResponseStreamLimit);

    public static RpcError Protocol(string message) =>
        new(Truncate(message), RpcErrorTypes.ProtocolError);

    private static string NotFoundErrorType(ServiceNotFoundException.NotFoundKind kind) =>
        kind switch
        {
            ServiceNotFoundException.NotFoundKind.Method => RpcErrorTypes.MethodNotFound,
            ServiceNotFoundException.NotFoundKind.Instance => RpcErrorTypes.InstanceNotFound,
            _ => RpcErrorTypes.ServiceNotFound,
        };

    /// <summary>
    /// The exception for an error a remote peer reported. Its text is the peer's, so it is cut like the errors this
    /// peer sends: an untrusted peer cannot make the host hold, log or trace megabytes of error text.
    /// </summary>
    public static RemoteServiceException FromRemote(string? message, string? type, string fallbackMessage)
        => new(Truncate(message ?? fallbackMessage), Truncate(type ?? "Unknown"));

    public static string Truncate(string value)
    {
        if (value.Length <= MaxReflectedValueLength)
        {
            return value;
        }

        var cutAt = MaxReflectedValueLength - 3;

        // Never end on an orphaned UTF-16 surrogate, which breaks strict UTF-8 encoding.
        if (char.IsHighSurrogate(value[cutAt - 1]))
        {
            // High half of a pair whose low half is being dropped: drop the high half too.
            cutAt--;
        }
        else if (char.IsLowSurrogate(value[cutAt - 1]) &&
                 (cutAt < 2 || !char.IsHighSurrogate(value[cutAt - 2])))
        {
            // A lone (unpaired) low surrogate at the boundary — already-malformed input — would otherwise
            // be kept as an orphan. Drop it. A low surrogate that completes a high surrogate just before
            // it is a valid pair fully inside the kept region and is left intact.
            cutAt--;
        }

        return value.Substring(0, cutAt) + "...";
    }
}
