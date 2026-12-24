using DotBoxD.Kernels.Bindings;
using DotBoxD.Kernels.Model;

namespace DotBoxD.Kernels.Sandbox;

/// <summary>
/// Decides how a failed binding call ends, for compiled and interpreted calls alike: which error the run sees and
/// which required failure audit is recorded.
/// </summary>
internal static class BindingCallFailures
{
    /// <summary>
    /// Records the required failure audit. Returns the error that replaces <paramref name="exception"/>, or null when
    /// the caller must rethrow it unchanged (a sandbox error, or the cancellation of the run itself). Before the call
    /// reached its binding, <paramref name="timeout"/> is the default lease, which never reports a timeout.
    /// </summary>
    public static SandboxRuntimeException? Resolve(
        SandboxContext context,
        BindingDescriptor descriptor,
        BindingAuditInvocation auditInvocation,
        BindingWallTimeTokenLease timeout,
        Exception exception)
    {
        if (exception is SandboxRuntimeException sandbox)
        {
            context.EnsureRequiredBindingFailureAudit(descriptor, auditInvocation, sandbox.Error.Code);
            return null;
        }

        if (context.CancellationToken.IsCancellationRequested)
        {
            context.EnsureRequiredBindingFailureAudit(descriptor, auditInvocation, SandboxErrorCode.Cancelled);
            return exception is OperationCanceledException
                ? null
                : throw new OperationCanceledException(context.CancellationToken);
        }

        var error = exception is OperationCanceledException && timeout.IsCancellationRequested
            ? new SandboxError(SandboxErrorCode.Timeout, $"binding '{descriptor.Id}' timed out")
            : new SandboxError(SandboxErrorCode.BindingFailure, $"binding '{descriptor.Id}' failed");
        context.EnsureRequiredBindingFailureAudit(descriptor, auditInvocation, error.Code);
        return new SandboxRuntimeException(error);
    }
}
