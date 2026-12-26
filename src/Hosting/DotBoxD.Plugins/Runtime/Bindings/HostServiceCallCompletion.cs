using DotBoxD.Kernels.Bindings;
using DotBoxD.Kernels.Runtime;
using DotBoxD.Kernels.Sandbox;

namespace DotBoxD.Hosting.Execution;

/// <summary>Finishes a host-service call that returned: converts its result and writes its audit.</summary>
internal static class HostServiceCallCompletion
{
    // The limit SandboxLiteralConstraints.IsOpaqueId puts on ids. It also bounds the redaction scan, which cannot be
    // interrupted, over a string the kernel chose.
    private const int MaxAuditedIdLength = 256;
    private const string RedactedEntity = "entity:[redacted]";

    /// <summary>Converts the returned payload, writes the call's success audit, and checks the run's limits.</summary>
    /// <remarks>
    /// A write that returned has changed host state, so it is recorded before anything else can fail the call: the
    /// conversion of its result, cancellation, or the deadline. Such a failure is then recorded in addition. A read
    /// is recorded only once the kernel can receive its value.
    /// </remarks>
    public static SandboxValue Complete(
        SandboxContext context,
        IAuditSink audit,
        string bindingId,
        string capability,
        SandboxEffect effects,
        DateTimeOffset startedAt,
        object? firstArgument,
        object? payload,
        Func<object?, SandboxValue>? marshalReturn)
    {
        var isWrite = (effects & SandboxEffect.HostStateWrite) != SandboxEffect.None;
        if (isWrite)
        {
            WriteAudit(context, audit, bindingId, capability, effects, startedAt, firstArgument);
        }

        var value = marshalReturn is null ? SandboxValue.Unit : marshalReturn(payload);
        context.Checkpoint();
        if (!isWrite)
        {
            WriteAudit(context, audit, bindingId, capability, effects, startedAt, firstArgument);
        }

        return value;
    }

    private static void WriteAudit(
        SandboxContext context,
        IAuditSink audit,
        string bindingId,
        string capability,
        SandboxEffect effects,
        DateTimeOffset startedAt,
        object? firstArgument)
        // The event is created for this one write, so the in-memory sink can number it without copying it.
        => OwnedAuditWrites.Write(audit, new SandboxAuditEvent(
            context.RunId,
            BindingAuditKinds.BindingCall,
            startedAt,
            true,
            BindingId: bindingId,
            CapabilityId: capability,
            Effect: effects & (SandboxEffect.HostStateRead | SandboxEffect.HostStateWrite),
            ResourceId: firstArgument is string id ? EntityResourceId(id) : bindingId,
            Fields: context.BindingAuditFields("host-service", startedAt)));

    // The kernel chooses the id, so an id the sanitizer would change is not recorded at all, like the target of a
    // plugin message.
    private static string EntityResourceId(string id)
    {
        if (id.Length > MaxAuditedIdLength || !IsUnchangedBySanitizer(id))
        {
            return RedactedEntity;
        }

        var resourceId = $"entity:{id}";
        // Behind the prefix, "//user:password@host" reads as a URI with credentials.
        return id.StartsWith("//", StringComparison.Ordinal) && !IsUnchangedBySanitizer(resourceId)
            ? RedactedEntity
            : resourceId;
    }

    private static bool IsUnchangedBySanitizer(string text)
        => string.Equals(AuditTextSanitizer.SanitizeAndRedact(text), text, StringComparison.Ordinal);
}
