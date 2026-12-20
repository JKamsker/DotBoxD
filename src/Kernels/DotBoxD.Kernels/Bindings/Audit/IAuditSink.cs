using System.Collections.ObjectModel;
using DotBoxD.Kernels.Sandbox;

namespace DotBoxD.Kernels.Bindings;

internal sealed class OwnedAuditEventSnapshot(IList<SandboxAuditEvent> list)
    : ReadOnlyCollection<SandboxAuditEvent>(list);

public interface IAuditSink
{
    long EventsWritten { get; }

    void Write(SandboxAuditEvent auditEvent);

    bool HasBindingAuditSince(
        BindingDescriptor descriptor,
        long checkpoint,
        bool success,
        SandboxErrorCode? expectedErrorCode,
        SandboxRunId runId,
        string moduleHash,
        string policyHash);
}
