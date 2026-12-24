using DotBoxD.Capabilities;
using DotBoxD.Kernels.Model;
using DotBoxD.Kernels.Sandbox;

namespace DotBoxD.Hosting.Capabilities;

/// <summary>
/// Classifies brokered operation outcomes for audit and records them without letting a failing sink
/// replace the operation's own exception. Reasons are fixed strings: exception messages are only used
/// for the broker's own denial exceptions, whose messages never contain paths, URIs or payloads.
/// </summary>
internal static class CapabilityOperationOutcome
{
    public const string Granted = "granted";
    public const string Denied = "denied";
    public const string Failed = "failed";
    public const string Cancelled = "cancelled";
    public const string TimedOut = "timed out";
    public const string Revoked = "revoked";
    public const string Expired = "expired";

    private static long _droppedAuditEvents;

    /// <summary>Number of audit events a sink failed to record in this process.</summary>
    public static long DroppedAuditEvents => Interlocked.Read(ref _droppedAuditEvents);

    /// <summary>Returns a redacted reason for a failed operation.</summary>
    /// <param name="exception">The exception that ended the operation.</param>
    /// <param name="context">Host context, used to recognize revocation.</param>
    /// <param name="callerToken">The caller's own cancellation token.</param>
    /// <param name="denialReason">Returns the broker's fixed denial text for its own denial exceptions.</param>
    /// <param name="expiryToken">Cancelled when the admitted grant expires during the operation.</param>
    public static string Classify(
        Exception exception,
        CapabilityBrokerContext context,
        CancellationToken callerToken,
        Func<Exception, string?> denialReason,
        CancellationToken expiryToken = default)
    {
        if (exception is OperationCanceledException)
        {
            return callerToken.IsCancellationRequested ? Cancelled
                : context.Session.RevocationToken.IsCancellationRequested ||
                  context.Policy.RevocationToken.IsCancellationRequested ||
                  !CapabilityAuthorizer.IsCurrent(context.Policy, context.Session) ? Revoked
                : expiryToken.IsCancellationRequested ? Expired
                : TimedOut;
        }

        if (denialReason(exception) is { } reason)
        {
            return $"{Denied}: {reason}";
        }

        return exception is SandboxRuntimeException
        {
            Error.Code: SandboxErrorCode.PermissionDenied or SandboxErrorCode.QuotaExceeded
        }
            ? $"{Denied}: resource policy"
            : Failed;
    }

    /// <summary>Records an audit event; sink exceptions are counted and never propagate.</summary>
    public static void Record(ICapabilityAuditSink sink, CapabilityAuditEvent auditEvent)
    {
        try
        {
            sink.Record(auditEvent);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // Sinks must not throw. A failure here must not mask the operation's result or exception.
            Interlocked.Increment(ref _droppedAuditEvents);
        }
    }
}
