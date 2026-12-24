using System.Runtime.CompilerServices;
using DotBoxD.Capabilities;
using DotBoxD.Kernels.Bindings;
using DotBoxD.Kernels.Model;
using DotBoxD.Kernels.Sandbox.Values;

namespace DotBoxD.Kernels.Sandbox;

public sealed partial class SandboxContext : IDisposable
{
    private DeterministicRandom? _deterministicRandom;
    private BindingReturnCreditTracker? _returnCredits;
    private string? _lastCapabilityId;
    private DateTimeOffset _lastCapabilityClock;
    private CapabilityGrant? _lastCapabilityGrant;
    private BindingCallSlots? _bindingSlots;
    private SandboxRunId? _runId;
    private IAuditSink? _audit;
    private int _callDepth;
    private int _disposed;

    public SandboxContext(
        SandboxRunId runId,
        SandboxPolicy policy,
        ResourceMeter budget,
        BindingRegistry bindings,
        IAuditSink audit,
        CancellationToken cancellationToken,
        IReadOnlySet<string>? allowedBindingIds = null,
        string? moduleHash = null,
        string? policyHash = null,
        CapabilitySession? capabilitySession = null)
        : this(
            runId,
            policy,
            budget,
            bindings,
            audit,
            cancellationToken,
            allowedBindingIds,
            moduleHash,
            policyHash,
            capabilitySession,
            initializeAuditEnvelopeLazily: false)
    {
    }

    private SandboxContext(
        SandboxRunId? runId,
        SandboxPolicy policy,
        ResourceMeter budget,
        BindingRegistry bindings,
        IAuditSink? audit,
        CancellationToken cancellationToken,
        IReadOnlySet<string>? allowedBindingIds,
        string? moduleHash,
        string? policyHash,
        CapabilitySession? capabilitySession,
        bool initializeAuditEnvelopeLazily)
    {
        _runId = runId;
        Policy = policy ?? throw new ArgumentNullException(nameof(policy));
        Budget = budget ?? throw new ArgumentNullException(nameof(budget));
        Bindings = bindings ?? throw new ArgumentNullException(nameof(bindings));
        _audit = initializeAuditEnvelopeLazily ? null : audit ?? throw new ArgumentNullException(nameof(audit));
        CancellationToken = SandboxCapabilitySessionState.Attach(this, capabilitySession, cancellationToken);
        AllowedBindingIds = allowedBindingIds;
        ModuleHash = moduleHash ?? "";
        PolicyHash = policyHash ?? "";
    }

    public SandboxRunId RunId
    {
        get => _runId ?? InitializeRunId();
    }
    public SandboxPolicy Policy { get; }
    public ResourceMeter Budget { get; }
    public BindingRegistry Bindings { get; }
    /// <summary>
    /// Gets the audit sink for the current execution flow. During a required-audit
    /// binding call, the default in-memory sink may be exposed through an invocation
    /// decorator that owns terminal evidence and suppresses late duplicates. Bindings
    /// should resolve this property for each invocation instead of reusing a host-retained
    /// sink alias. Custom sinks retain their public checkpoint contract and remain
    /// responsible for cross-invocation concurrency and atomic persistence semantics.
    /// </summary>
    public IAuditSink Audit
    {
        get
        {
            var audit = _audit ?? InitializeAudit();
            return BindingAuditInvocationSink.CurrentFor(this) ?? audit;
        }
    }

    public CancellationToken CancellationToken { get; }
    public string ModuleHash { get; }
    public string PolicyHash { get; }
    private IReadOnlySet<string>? AllowedBindingIds { get; }

    internal IAuditSink? AuditIfCreated => Volatile.Read(ref _audit);

    internal static SandboxContext CreateWithLazyAuditEnvelope(
        SandboxRunId? runId,
        SandboxPolicy policy,
        ResourceMeter budget,
        BindingRegistry bindings,
        CancellationToken cancellationToken,
        IReadOnlySet<string>? allowedBindingIds,
        string moduleHash,
        string policyHash,
        CapabilitySession? capabilitySession = null)
        => new(
            runId,
            policy,
            budget,
            bindings,
            audit: null,
            cancellationToken,
            allowedBindingIds,
            moduleHash,
            policyHash,
            capabilitySession,
            initializeAuditEnvelopeLazily: true);

    private SandboxRunId InitializeRunId()
    {
        var created = SandboxRunId.New();
        return Interlocked.CompareExchange(ref _runId, created, null) ?? created;
    }

    private IAuditSink InitializeAudit()
    {
        var created = new InMemoryAuditSink();
        return Interlocked.CompareExchange(ref _audit, created, null) ?? created;
    }

    public void RequireCapability(string capabilityId)
    {
        _ = GetCapability(capabilityId);
    }

    private CapabilityGrant GetLocalCapability(string capabilityId)
    {
        var now = EffectiveGrantClock;
        if (_lastCapabilityGrant is { } cachedGrant &&
            _lastCapabilityClock == now &&
            string.Equals(_lastCapabilityId, capabilityId, StringComparison.Ordinal))
        {
            return cachedGrant;
        }

        // Single indexed lookup resolves the grant once and reuses it for permission and fetch.

        if (Policy.TryGetGrant(capabilityId, now, out var grant))
        {
            _lastCapabilityId = capabilityId;
            _lastCapabilityClock = now;
            _lastCapabilityGrant = grant;
            return grant;
        }

        throw DenyCapability(capabilityId);
    }


    private SandboxRuntimeException DenyCapability(string capabilityId, string? reason = null)
    {
        Audit.Write(new SandboxAuditEvent(
            RunId,
            "PolicyDenied",
            AuditTimestamp(),
            Success: false,
            CapabilityId: capabilityId,
            ResourceId: $"capability:{capabilityId}",
            ErrorCode: SandboxErrorCode.PermissionDenied,
            Message: $"capability {capabilityId} denied: {reason ?? "not granted"}"));
        return new SandboxRuntimeException(new SandboxError(
            SandboxErrorCode.PermissionDenied,
            $"capability {capabilityId} is not granted"));
    }

    internal BindingDescriptor GetBindingDescriptor(string id) => GetBindingSlot(id).Descriptor;

    /// <summary>The run's resolved slot of the registered binding <paramref name="id"/>.</summary>
    internal BindingCallSlot GetBindingSlot(string id)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        return _bindingSlots?.Find(id) ?? AddBindingSlot(id, Bindings.GetDescriptor(id));
    }

    /// <summary>
    /// The slot of <paramref name="descriptor"/>, or null when it is not the registry's own descriptor: a host may
    /// charge any descriptor, and that one must neither be cached under a registered id nor skip a check.
    /// </summary>
    internal BindingCallSlot? FindBindingSlot(BindingDescriptor descriptor)
        => _bindingSlots?.Find(descriptor) ??
           (Bindings.TryGetDescriptor(descriptor.Id, out var registered) && ReferenceEquals(registered, descriptor)
               ? AddBindingSlot(descriptor.Id, descriptor)
               : null);

    private BindingCallSlot AddBindingSlot(string id, BindingDescriptor descriptor)
        => (_bindingSlots ??= new BindingCallSlots()).Add(id, new BindingCallSlot(Policy, AllowedBindingIds, descriptor));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void ChargeFuel(long amount)
    {
        CancellationToken.ThrowIfCancellationRequested();
        Budget.ChargeFuel(amount);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void ChargeLoopIteration(long fuelAmount)
    {
        CancellationToken.ThrowIfCancellationRequested();
        Budget.ChargeLoopIteration(fuelAmount);
    }

    public void ChargeLoopIterations(long iterations, long fuelPerIteration)
    {
        CancellationToken.ThrowIfCancellationRequested();
        Budget.ChargeLoopIterations(iterations, fuelPerIteration);
    }


    internal bool CanBulkChargeLoopIterations(long iterations, long fuelPerIteration)
        => Budget.CanChargeLoopIterations(iterations, fuelPerIteration);

    public void Checkpoint()
    {
        CancellationToken.ThrowIfCancellationRequested();
        Budget.CheckDeadline();
    }


    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void EnterCall()
    {
        if (++_callDepth > Budget.Limits.MaxCallDepth)
        {
            throw new SandboxRuntimeException(new SandboxError(SandboxErrorCode.QuotaExceeded, "call depth exceeded"));
        }

        EnsureSufficientExecutionStack();
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void ExitCall()
    {
        if (_callDepth > 0)
        {
            _callDepth--;
        }
    }

    public void ChargeAllocation(long bytes)
    {
        CancellationToken.ThrowIfCancellationRequested();
        Budget.ChargeAllocation(bytes);
    }

    public void ChargeCollection(SandboxValue value) => Budget.ChargeCollection(value, CancellationToken);

    public void ChargeValue(SandboxValue value) => Budget.ChargeValue(value, CancellationToken);

    /// <summary>Charges a precomputed value shape and its scan fuel.</summary>
    internal void ChargeComposedValue(in ShapeInfo info)
    {
        CancellationToken.ThrowIfCancellationRequested();
        var scanFuel = info.Nodes / 64;
        if (scanFuel > 0)
        {
            Budget.ChargeFuel(scanFuel);
        }

        Budget.ChargeValueShape(info.Shape);
    }

    public void ChargeLogEvent(string message) => Budget.ChargeLogEvent(message);

    /// <summary>Releases execution-scoped resources.</summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        ReleaseExecutionResources();
        SandboxCapabilitySessionState.Remove(this);
    }

}
