using DotBoxD.Kernels.Model;
using DotBoxD.Kernels.Sandbox;
using DotBoxD.Plugins.Runtime;
using DotBoxD.Plugins.Runtime.Input;
using DotBoxD.Plugins.Runtime.Lifecycle;
using SandboxHost = DotBoxD.Hosting.Execution.SandboxHost;

namespace DotBoxD.Plugins.Kernel;

public sealed partial class InstalledKernel
{
    private readonly object _typedValueGate = new();
    private readonly object _updateModeGate = new();
    private readonly object _lifecycleGate = new();
    private readonly SemaphoreSlim _executionGate = new(1, 1);
    private readonly SandboxHost _host;
    private readonly ExecutionPlan _plan;
    private readonly ExecutionMode _executionMode;
    private readonly KernelEntrypoints _entrypoints;
    private readonly LiveStateSyncRegistry _liveStateSync;
    private readonly PluginExecutionObserver _executionObserver = new();
    private readonly PluginEventAdapterValidationCache _adapterValidation = new();
    private readonly Dictionary<Type, object> _typedValues = [];
    private readonly Dictionary<Type, LiveUpdateMode> _updateModes = [];
    private readonly PendingLiveUpdateQueue _pendingLiveUpdates = new();
    private readonly CancellationTokenSource _revocation = new();
    private readonly TaskCompletionSource _revocationCancellationCallbacksCompleted =
        new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly object? _ownerId;
    private readonly SandboxExecutionOptions _executionOptions;
    private readonly SandboxFunction? _rpcEntrypointFunction;
    private readonly int _rpcCallerArgumentCount;
    private int _revoked;

    internal InstalledKernel(
        SandboxHost host,
        ExecutionPlan plan,
        PluginPackage package,
        ExecutionMode executionMode,
        object? ownerId = null,
        DotBoxD.Capabilities.CapabilitySession? capabilitySession = null)
    {
        _host = host;
        _plan = plan;
        _executionMode = executionMode;
        _ownerId = ownerId;
        Package = package;
        Manifest = package.Manifest;
        InstallId = LocalTerminalIdentity.CreateInstallId();
        Value = LiveSettingStore.FromDefinitions(Manifest.LiveSettings, plan.Budget.MaxStringLength);
        _entrypoints = package.Entrypoints;
        _liveStateSync = new LiveStateSyncRegistry(GetUpdateMode);
        _executionOptions = new SandboxExecutionOptions { Mode = executionMode, SuppressSuccessfulRunSummaryAudit = true };
        _rpcEntrypointFunction = FindRpcEntrypoint(package);
        _rpcCallerArgumentCount = _rpcEntrypointFunction is null
            ? 0
            : _rpcEntrypointFunction.Parameters.Count - Manifest.LiveSettings.Count;
        PinCompiledExecutables();
        if (plan.Policy.CapabilityPolicy is { } policy)
        {
            var session = capabilitySession ?? throw new InvalidOperationException(
                "A shared capability policy requires a host capability session.");
            _executionOptions = _executionOptions with { CapabilitySession = session };
            RegisterRevocation(policy.RevocationToken);
            if (session.RevocationToken != policy.RevocationToken)
            {
                RegisterRevocation(session.RevocationToken);
            }
        }
    }

    private void RegisterRevocation(CancellationToken token)
    {
        var registration = token.UnsafeRegister(static value => ((InstalledKernel)value!).Revoke(), this);
        RegisterRevocationCallback(_ => registration.Unregister());
    }

    /// <summary>
    /// The host capability session this kernel executes under, or <see langword="null"/> when it was
    /// installed without a shared capability policy. Pass it as the caller of
    /// <see cref="InvokeServerExtensionAsync(DotBoxD.Capabilities.CapabilitySession, IReadOnlyList{SandboxValue}, CancellationToken)"/>
    /// only when the host itself acts for the installing plugin.
    /// </summary>
    public DotBoxD.Capabilities.CapabilitySession? CapabilitySession => _executionOptions.CapabilitySession;

    public PluginPackage Package { get; }
    public PluginManifest Manifest { get; }
    public string InstallId { get; }
    public string? CallbackSubscriptionId => Package.CallbackSubscriptionId;
    public LiveSettingStore Value { get; }
    public Exception? LastAsyncUpdateError => _pendingLiveUpdates.LastError;
    public PluginExecutionObservation? LastExecution => _executionObserver.Last;
    public IReadOnlyList<PluginExecutionObservation> ExecutionObservations => _executionObserver.Snapshot();
    public bool IsRevoked => Volatile.Read(ref _revoked) != 0;
    internal CancellationToken RevocationToken => _revocation.Token;

    public TypedInstalledKernel<TSettings> As<TSettings>() where TSettings : class => new(this);

    /// <summary>
    /// Opaque owner token of the session that installed this kernel, or <c>null</c> for kernels
    /// installed directly on the server (no session). Used by <see cref="KernelRegistry"/> to reject
    /// cross-owner id reuse so one plugin cannot replace another plugin's kernel.
    /// </summary>
    public object? OwnerId => _ownerId;

    /// <summary>The installing session's <see cref="PluginSession.KernelIdNamespace"/>; <see langword="null"/> is the shared namespace.</summary>
    public string? KernelIdNamespace => (_ownerId as PluginSession)?.KernelIdNamespace;

    internal void RegisterStateSynchronizer(Type stateType, Action synchronize)
        => _liveStateSync.Register(stateType, synchronize);

    internal TSettings GetTypedValue<TSettings>() where TSettings : class
    {
        if (typeof(TSettings).IsInterface)
        {
            return Value.As<TSettings>(() => IsRevoked);
        }

        lock (_typedValueGate)
        {
            if (_typedValues.TryGetValue(typeof(TSettings), out var value))
            {
                return (TSettings)value;
            }

            var created = LiveKernelValueFactory.Create<TSettings>(this);
            _typedValues[typeof(TSettings)] = created;
            return created;
        }
    }

    internal LiveUpdateMode GetUpdateMode(Type stateType)
    {
        lock (_updateModeGate)
        {
            return _updateModes.TryGetValue(stateType, out var mode) ? mode : LiveUpdateMode.Sync;
        }
    }

    internal void SetUpdateMode(Type stateType, LiveUpdateMode mode)
    {
        if (!Enum.IsDefined(mode))
        {
            throw new ArgumentOutOfRangeException(nameof(mode), mode, "Live update mode is not supported.");
        }

        PluginKernelRevocation.ThrowIfRevoked(IsRevoked);
        lock (_updateModeGate)
        {
            _updateModes[stateType] = mode;
        }
    }

    public async ValueTask FlushUpdatesAsync(CancellationToken cancellationToken = default)
    {
        PluginKernelRevocation.ThrowIfRevoked(IsRevoked);
        cancellationToken.ThrowIfCancellationRequested();
        _pendingLiveUpdates.ClearError();
        await _pendingLiveUpdates.FlushAsync(cancellationToken).ConfigureAwait(false);
        lock (_lifecycleGate)
        {
            PluginKernelRevocation.ThrowIfRevoked(IsRevoked);
            _liveStateSync.SynchronizeForFlush();
        }
    }

    public async ValueTask<bool> ShouldHandleAsync<TEvent>(
        IPluginEventAdapter<TEvent> adapter,
        TEvent e,
        CancellationToken cancellationToken = default)
    {
        await AcquireExecutionGateAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            PluginKernelRevocation.ThrowIfRevoked(IsRevoked);
            var parameters = ValidateFor(adapter);
            var input = BuildInput(adapter, e, _entrypoints.ShouldHandle, parameters, cancellationToken);
            var result = await ExecutePreparedAsync(_entrypoints.ShouldHandle, input, cancellationToken, adapter.EventName).ConfigureAwait(false);
            PluginKernelRevocation.ThrowIfRevoked(IsRevoked);
            return AsShouldHandleResult(result);
        }
        finally
        {
            _executionGate.Release();
        }
    }

    public async ValueTask HandleAsync<TEvent>(
        IPluginEventAdapter<TEvent> adapter,
        TEvent e,
        CancellationToken cancellationToken = default)
    {
        await AcquireExecutionGateAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            PluginKernelRevocation.ThrowIfRevoked(IsRevoked);
            var parameters = ValidateFor(adapter);
            var input = BuildInput(adapter, e, _entrypoints.Handle, parameters, cancellationToken);
            _ = await ExecutePreparedAsync(_entrypoints.Handle, input, cancellationToken, adapter.EventName).ConfigureAwait(false);
            PluginKernelRevocation.ThrowIfRevoked(IsRevoked);
        }
        finally
        {
            _executionGate.Release();
        }
    }

    internal async ValueTask InvokeAsync<TEvent>(
        IPluginEventAdapter<TEvent> adapter,
        TEvent e,
        CancellationToken cancellationToken = default)
    {
        try
        {
            await AcquireExecutionGateAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (SandboxRuntimeException) when (IsRevoked)
        {
            // Revoked while queued on the execution gate: skip silently rather than fault the publish.
            return;
        }

        try
        {
            if (IsRevoked)
            {
                return;
            }

            var parameters = ValidateFor(adapter);
            var input = BuildInput(adapter, e, _entrypoints.ShouldHandle, parameters, cancellationToken);
            var result = await ExecutePreparedAsync(_entrypoints.ShouldHandle, input, cancellationToken, adapter.EventName).ConfigureAwait(false);
            if (AsShouldHandleResult(result))
            {
                if (IsRevoked)
                {
                    return;
                }

                if (UsesReusableNoAuditInput(_entrypoints.ShouldHandle) &&
                    !UsesReusableNoAuditInput(_entrypoints.Handle))
                {
                    input = SnapshotInput(input);
                }

                _ = await ExecutePreparedAsync(_entrypoints.Handle, input, cancellationToken, adapter.EventName).ConfigureAwait(false);
            }
        }
        finally
        {
            _executionGate.Release();
        }
    }

    // Acquires the per-kernel execution gate so that Revoke() unblocks any queued waiter. The
    // uncontended path takes the semaphore synchronously (no allocation, preserving the hot path);
    // only when it must actually wait does it link the caller's token with the revocation token so a
    // concurrent Revoke() cancels the wait. A wait cancelled by revocation surfaces as the standard
    // "capability was revoked" SandboxRuntimeException; a wait cancelled by the caller surfaces as
    // OperationCanceledException.
    private async ValueTask AcquireExecutionGateAsync(CancellationToken cancellationToken)
    {
        PluginKernelRevocation.ThrowIfRevoked(IsRevoked);
        cancellationToken.ThrowIfCancellationRequested();
        if (_executionGate.Wait(0, CancellationToken.None))
        {
            return;
        }

        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _revocation.Token);
        try
        {
            await _executionGate.WaitAsync(linked.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (IsRevoked && !cancellationToken.IsCancellationRequested)
        {
            PluginKernelRevocation.ThrowIfRevoked(true);
            throw;
        }

        PluginKernelRevocation.ThrowIfRevoked(IsRevoked);
    }

    private static bool AsShouldHandleResult(SandboxValue result)
    {
        if (result is not BoolValue handled)
        {
            throw new SandboxRuntimeException(new SandboxError(SandboxErrorCode.ValidationError, "kernel ShouldHandle returned a non-bool value"));
        }

        return handled.Value;
    }

    internal IReadOnlyList<Parameter> ValidateFor<TEvent>(IPluginEventAdapter<TEvent> adapter)
        => _adapterValidation.Validate(Manifest, _plan, _entrypoints, adapter);



}
