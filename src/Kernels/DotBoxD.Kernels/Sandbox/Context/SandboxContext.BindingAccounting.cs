using DotBoxD.Kernels.Bindings;
using DotBoxD.Kernels.Model;
using DotBoxD.Kernels.Sandbox.Values;

namespace DotBoxD.Kernels.Sandbox;

public sealed partial class SandboxContext : IDisposable
{
    public long AuditCheckpoint() => Audit.EventsWritten;

    internal long AuditCheckpoint(BindingDescriptor descriptor)
        => descriptor.AuditLevel == AuditLevel.None ? 0 : AuditCheckpoint();

    /// <summary>
    /// Starts one binding call's required audit. The sink's event count, which costs an AsyncLocal lookup and a
    /// lock, is read only when a custom sink needs it as the checkpoint: an in-memory invocation sink records its
    /// own terminal evidence and never reads the checkpoint.
    /// </summary>
    internal BindingAuditInvocation BeginBindingAuditInvocation(
        BindingDescriptor descriptor,
        bool flowsAmbiently = true)
    {
        if (descriptor.AuditLevel == AuditLevel.None)
        {
            return new BindingAuditInvocation(0);
        }

        var audit = _audit ?? InitializeAudit();
        return audit is InMemoryAuditSink inMemoryAudit
            ? new BindingAuditInvocation(0, new BindingAuditInvocationSink(this, inMemoryAudit, descriptor, flowsAmbiently))
            : new BindingAuditInvocation(AuditCheckpoint());
    }

    internal BindingAuditInvocation BeginBindingAuditInvocation(
        BindingDescriptor descriptor,
        long checkpoint,
        bool flowsAmbiently = true)
    {
        if (descriptor.AuditLevel == AuditLevel.None)
        {
            return new BindingAuditInvocation(checkpoint);
        }

        var audit = _audit ?? InitializeAudit();
        // IsAsync is a declaration hint; with the runtime-async grant a binding may
        // legitimately return pending even when under-declared, so audit identity
        // follows the required-audit contract instead. Exact append-and-seal uses the
        // in-memory sink's private event gate; custom IAuditSink implementations expose
        // separate Write/Has operations and retain their public checkpoint contract.
        if (audit is not InMemoryAuditSink inMemoryAudit)
        {
            return new BindingAuditInvocation(checkpoint);
        }

        return new BindingAuditInvocation(
            checkpoint,
            new BindingAuditInvocationSink(this, inMemoryAudit, descriptor, flowsAmbiently));
    }

    public void EnsureRequiredBindingSuccessAudit(BindingDescriptor descriptor, long checkpoint)
    {
        if (descriptor.AuditLevel == AuditLevel.None ||
            Audit.HasBindingAuditSince(descriptor, checkpoint, success: true, null, RunId, ModuleHash, PolicyHash))
        {
            return;
        }

        throw new SandboxRuntimeException(new SandboxError(
            SandboxErrorCode.BindingFailure,
            $"binding '{descriptor.Id}' did not emit a required audit event"));
    }

    internal void EnsureRequiredBindingSuccessAudit(
        BindingDescriptor descriptor,
        BindingAuditInvocation invocation)
    {
        if (descriptor.AuditLevel == AuditLevel.None)
        {
            return;
        }

        if (invocation.Sink is null)
        {
            EnsureRequiredBindingSuccessAudit(descriptor, invocation.Checkpoint);
            return;
        }

        if (!invocation.Sink.TrySealSuccess())
        {
            throw new SandboxRuntimeException(new SandboxError(
                SandboxErrorCode.BindingFailure,
                $"binding '{descriptor.Id}' did not emit a required audit event"));
        }
    }

    public void EnsureRequiredBindingFailureAudit(
        BindingDescriptor descriptor,
        long checkpoint,
        SandboxErrorCode errorCode)
    {
        if (descriptor.AuditLevel == AuditLevel.None ||
            Audit.HasBindingAuditSince(descriptor, checkpoint, success: false, errorCode, RunId, ModuleHash, PolicyHash))
        {
            return;
        }

        var afterSuccessAudit =
            Audit.HasBindingAuditSince(descriptor, checkpoint, success: true, null, RunId, ModuleHash, PolicyHash);
        OwnedAuditWrites.Write(Audit, CreateRequiredBindingFailureAudit(descriptor, errorCode, afterSuccessAudit));
    }

    internal void EnsureRequiredBindingFailureAudit(
        BindingDescriptor descriptor,
        BindingAuditInvocation invocation,
        SandboxErrorCode errorCode)
    {
        if (descriptor.AuditLevel == AuditLevel.None)
        {
            return;
        }

        if (invocation.Sink is null)
        {
            EnsureRequiredBindingFailureAudit(descriptor, invocation.Checkpoint, errorCode);
            return;
        }

        invocation.Sink.EnsureFailure(errorCode);
    }

    internal SandboxAuditEvent CreateRequiredBindingFailureAudit(
        BindingDescriptor descriptor,
        SandboxErrorCode errorCode,
        bool afterSuccessAudit = false)
    {
        var timestamp = AuditTimestamp();
        return new SandboxAuditEvent(
            RunId,
            BindingAuditKinds.BindingCall,
            timestamp,
            Success: false,
            BindingId: descriptor.Id,
            CapabilityId: descriptor.RequiredCapability,
            Effect: descriptor.Effects,
            ResourceId: $"binding:{descriptor.Id}",
            ErrorCode: errorCode,
            Message: afterSuccessAudit
                ? "binding failed after emitting its success audit"
                : "binding failed before emitting audit",
            Fields: BindingAuditFields("binding", timestamp));
    }

    public IReadOnlyDictionary<string, string> BindingAuditFields(
        string resourceKind,
        DateTimeOffset startedAt,
        long? bytesRead = null,
        long? bytesWritten = null)
        => Kernels.Bindings.BindingAuditFields.Create(
            resourceKind,
            startedAt,
            ModuleHash,
            PolicyHash,
            Policy.Deterministic,
            bytesRead,
            bytesWritten);

    public void ChargeBindingCall(BindingDescriptor descriptor)
        => ChargeBindingCall(descriptor, FindBindingSlot(descriptor)?.IsAdmitted == true);

    /// <summary>
    /// Admits and charges one dispatched call: the binding must be referenced by the plan and granted, then the call
    /// and its base fuel are charged, then an async binding needs the async grant.
    /// </summary>
    internal void AdmitBindingCall(BindingCallSlot slot)
    {
        ChargeBindingCall(slot.Descriptor, slot.IsAdmitted);
        if (!slot.IsAsyncAdmitted && !AsyncEnabled)
        {
            throw new SandboxRuntimeException(new SandboxError(
                SandboxErrorCode.PermissionDenied,
                $"binding '{slot.Descriptor.Id}' requires the '{RuntimeCapabilityIds.Async}' capability"));
        }
    }

    private void ChargeBindingCall(BindingDescriptor descriptor, bool isAdmitted)
    {
        if (!isAdmitted)
        {
            RequireBindingAdmission(descriptor);
        }

        Budget.ChargeHostCall(descriptor.Id, descriptor.CostModel.MaxCallsPerRun);
        ChargeFuel(descriptor.CostModel.BaseFuel);
    }

    private void RequireBindingAdmission(BindingDescriptor descriptor)
    {
        if (AllowedBindingIds is not null && !AllowedBindingIds.Contains(descriptor.Id))
        {
            throw new SandboxRuntimeException(new SandboxError(
                SandboxErrorCode.ValidationError,
                $"binding '{descriptor.Id}' is not referenced by the verified execution plan"));
        }

        if (descriptor.RequiredCapability is not null)
        {
            AuthorizeSharedBinding(descriptor, descriptor.RequiredCapability);
            _ = GetLocalCapability(descriptor.RequiredCapability);
        }
    }

    public SandboxValue ChargeBindingReturn(BindingDescriptor descriptor, SandboxValue value)
        => ChargeBindingReturn(descriptor, value, returnPlan: null);

    internal SandboxValue ChargeBindingReturn(BindingCallSlot slot, SandboxValue value)
        => ChargeBindingReturn(slot.Descriptor, value, slot.ReturnPlan);

    private SandboxValue ChargeBindingReturn(
        BindingDescriptor descriptor,
        SandboxValue value,
        SandboxFlatTypeShapePlan? returnPlan)
    {
        var shape = SandboxValidatedValueShapeMeter.MeasureBindingReturn(
            value,
            descriptor.ReturnType,
            descriptor.Id,
            Budget.Limits,
            CancellationToken,
            Budget,
            returnPlan);

        if (_returnCredits is null || !_returnCredits.TryConsume(value))
        {
            Budget.ChargeValueShape(shape);
        }

        if (shape.StringBytes > 0 && descriptor.CostModel.PerByteFuel > 0)
        {
            ChargeFuel(CheckedReturnFuel(shape.StringBytes, descriptor.CostModel.PerByteFuel));
        }

        return value;
    }

    private static long CheckedReturnFuel(long bytes, long perByteFuel)
    {
        try
        {
            return checked(bytes * perByteFuel);
        }
        catch (OverflowException)
        {
            throw new SandboxRuntimeException(new SandboxError(
                SandboxErrorCode.QuotaExceeded,
                "binding return fuel budget exhausted"));
        }
    }
}
