using DotBoxD.Kernels.Sandbox;

namespace DotBoxD.Kernels.Bindings;

/// <summary>
/// Writes audit events that framework code created for exactly one write and never touches again. The in-memory
/// sink numbers such an event in place instead of copying it with its sequence number; any other sink gets the
/// ordinary public <see cref="IAuditSink.Write"/>. The recorded events are the same either way.
/// </summary>
internal static class OwnedAuditWrites
{
    internal static void Write(IAuditSink sink, SandboxAuditEvent auditEvent)
    {
        switch (sink)
        {
            case BindingAuditInvocationSink invocation:
                invocation.WriteOwned(auditEvent);
                break;
            case InMemoryAuditSink inMemory:
                inMemory.WriteOwned(auditEvent);
                break;
            default:
                sink.Write(auditEvent);
                break;
        }
    }
}
