using DotBoxD.Hosting.Execution;
using DotBoxD.Kernels.Bindings;
using DotBoxD.Kernels.Model;
using DotBoxD.Kernels.Runtime;
using DotBoxD.Kernels.Sandbox;
using CompiledRuntime = DotBoxD.Kernels.Runtime.CompiledRuntime;

namespace DotBoxD.Plugins.Runtime;

public static class PluginMessageBindings
{
    public const string SendBindingId = "host.message.send";
    public const string CapabilityId = "host.message.write";

    /// <summary>Shared-policy action authorized on the message target id.</summary>
    public const string SendAction = "send";

    public static SandboxHostBuilder AddPluginMessageBindings(
        this SandboxHostBuilder builder,
        IPluginMessageSink sink)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.AddBinding(CreateSend(sink));
        return builder;
    }

    public static BindingDescriptor CreateSend(IPluginMessageSink sink)
    {
        ArgumentNullException.ThrowIfNull(sink);

        var invoker = new PluginMessageSendInvoker(sink);
        return new BindingDescriptor(
            SendBindingId,
            SemVersion.One,
            [SandboxType.String, SandboxType.String],
            SandboxType.Unit,
            SandboxEffect.Cpu | SandboxEffect.HostStateWrite | SandboxEffect.Audit,
            CapabilityId,
            new BindingCostModel(5, MaxCallsPerRun: 100),
            AuditLevel.PerResource,
            BindingSafety.SideEffectingExternal,
            invoker.Invoke,
            CompiledBinding.RuntimeStub(typeof(CompiledRuntime).FullName!, nameof(Kernels.Runtime.CompiledRuntime.CallBinding)),
            PluginMessageGrantPolicy.Validate)
        {
            IsAsync = true,
            AuditKind = BindingAuditKinds.PluginMessage,
            AuthorizesCapabilityResource = true
        };
    }

    private static string Sanitize(string value)
    {
        for (var i = 0; i < value.Length; i++)
        {
            if (char.IsControl(value[i]))
            {
                return SanitizeWithControlCharacters(value);
            }
        }

        return value;
    }

    private static string SanitizeWithControlCharacters(string value)
    {
        var chars = value.ToCharArray();
        for (var i = 0; i < chars.Length; i++)
        {
            if (char.IsControl(chars[i]))
            {
                chars[i] = ' ';
            }
        }

        return new string(chars);
    }

    private static string SanitizeResourceTargetId(string targetId)
    {
        var sanitized = AuditTextSanitizer.SanitizeAndRedact(targetId);
        return string.Equals(sanitized, targetId, StringComparison.Ordinal)
            ? targetId
            : "[redacted]";
    }

    private static SandboxValue CompleteSend(
        SandboxContext context,
        IAuditSink audit,
        string targetId,
        string message,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        // Redacting kernel-controlled text can take a while, so it runs before the deadline check: a dispatcher
        // relies on nothing but the append following that check (see IExplicitAuditBindingInvoker).
        var resourceId = $"target:{SanitizeResourceTargetId(targetId)}";
        var auditMessage = AuditTextSanitizer.SanitizeAndRedact(message);
        context.Checkpoint();

        var timestamp = DateTimeOffset.UtcNow;
        var fields = BindingAuditFields.CreateForPluginMessage(
            timestamp,
            context.ModuleHash,
            context.PolicyHash,
            context.Policy.Deterministic,
            message.Length);
        // The event is created for this one write, so the in-memory sink can number it without copying it.
        OwnedAuditWrites.Write(audit, new SandboxAuditEvent(
            context.RunId,
            BindingAuditKinds.PluginMessage,
            timestamp,
            true,
            BindingId: SendBindingId,
            CapabilityId: CapabilityId,
            Effect: SandboxEffect.HostStateWrite,
            ResourceId: resourceId,
            Message: auditMessage,
            Fields: fields));
        return SandboxValue.Unit;
    }

    // Takes the call's audit sink explicitly (see IExplicitAuditBindingInvoker), so the runtime need not flow the
    // binding invocation through an AsyncLocal on every send.
    private sealed class PluginMessageSendInvoker(IPluginMessageSink sink)
        : ITwoArgumentBindingInvoker, IExplicitAuditBindingInvoker
    {
        public ValueTask<SandboxValue> Invoke(
            SandboxContext context,
            IReadOnlyList<SandboxValue> args,
            CancellationToken cancellationToken)
            => Invoke(context, args[0], args[1], context.Audit, cancellationToken);

        public ValueTask<SandboxValue> Invoke(
            SandboxContext context,
            SandboxValue arg0,
            SandboxValue arg1,
            CancellationToken cancellationToken)
            => Invoke(context, arg0, arg1, context.Audit, cancellationToken);

        // The dispatchers check the argument count first, so a one-argument call never reaches a two-argument binding.
        public ValueTask<SandboxValue> Invoke(
            SandboxContext context,
            SandboxValue arg0,
            IAuditSink audit,
            CancellationToken cancellationToken)
            => throw new SandboxRuntimeException(new SandboxError(
                SandboxErrorCode.ValidationError,
                "host.message.send requires a target ID and a message"));

        public ValueTask<SandboxValue> Invoke(
            SandboxContext context,
            SandboxValue arg0,
            SandboxValue arg1,
            IAuditSink audit,
            CancellationToken cancellationToken)
        {
            var targetId = ((StringValue)arg0).Value;
            if (!SandboxLiteralConstraints.IsOpaqueId(targetId))
            {
                throw new SandboxRuntimeException(new SandboxError(
                    SandboxErrorCode.InvalidInput,
                    "host.message.send denied: target ID is invalid"));
            }

            var options = PluginMessageGrantPolicy.ReadOptions(context.GetCapabilityForResource(CapabilityId));
            if (context.Policy.CapabilityPolicy is not null &&
                !context.AuthorizeCapability(CapabilityId, targetId, SendAction).Allowed)
            {
                throw new SandboxRuntimeException(new SandboxError(
                    SandboxErrorCode.PermissionDenied,
                    "host.message.send denied: target is not granted by the shared capability policy"));
            }

            if (!options.AllowsTarget(targetId))
            {
                throw new SandboxRuntimeException(new SandboxError(
                    SandboxErrorCode.PermissionDenied,
                    "host.message.send denied: target is not in the granted recipient set"));
            }

            var message = Sanitize(((StringValue)arg1).Value);
            if (options.MaxMessageLength is { } maxMessageLength && message.Length > maxMessageLength)
            {
                throw new SandboxRuntimeException(new SandboxError(
                    SandboxErrorCode.QuotaExceeded,
                    "host.message.send denied: message exceeds the granted length limit"));
            }

            cancellationToken.ThrowIfCancellationRequested();
            context.CancellationToken.ThrowIfCancellationRequested();
            var send = sink.SendAsync(targetId, message, cancellationToken);
            if (!send.IsCompletedSuccessfully)
            {
                return AwaitSendAsync(send, context, audit, targetId, message, cancellationToken);
            }

            send.GetAwaiter().GetResult();
            return ValueTask.FromResult(CompleteSend(context, audit, targetId, message, cancellationToken));
        }

        private static async ValueTask<SandboxValue> AwaitSendAsync(
            ValueTask send,
            SandboxContext context,
            IAuditSink audit,
            string targetId,
            string message,
            CancellationToken cancellationToken)
        {
            await send.ConfigureAwait(false);
            return CompleteSend(context, audit, targetId, message, cancellationToken);
        }
    }
}
