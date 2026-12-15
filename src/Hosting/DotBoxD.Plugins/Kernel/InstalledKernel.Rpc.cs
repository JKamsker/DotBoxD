using DotBoxD.Kernels.Model;
using DotBoxD.Kernels.Sandbox;
using DotBoxD.Plugins.Runtime;

namespace DotBoxD.Plugins.Kernel;

/// <summary>
/// Request/response invocation for a <b>server extension</b> kernel: the path that runs a verified
/// batch entrypoint server-side in one call and returns its result. Kept in a partial alongside the
/// event <c>ShouldHandle</c>/<c>Handle</c> path in <see cref="InstalledKernel"/>.
/// </summary>
public sealed partial class InstalledKernel
{
    /// <summary>
    /// Invokes the kernel's server-extension entrypoint request/response: the caller arguments are bound to the
    /// entrypoint's leading parameters (live settings fill the trailing ones), the verified IR runs once
    /// under the execution gate, and its result value is returned. Unlike <see cref="HandleAsync"/> the
    /// result is not discarded. The kernel must have been installed via
    /// <see cref="PluginServer.InstallServerExtensionAsync"/> (its manifest declares the rpcEntrypoint).
    /// A kernel installed with a shared capability policy rejects this overload; use the overload that
    /// names the caller so the kernel never runs under its installer's identity for an unknown caller.
    /// </summary>
    public ValueTask<SandboxValue> InvokeServerExtensionAsync(
        IReadOnlyList<SandboxValue> arguments,
        CancellationToken cancellationToken = default)
        => InvokeServerExtensionCoreAsync(caller: null, arguments, cancellationToken);

    /// <summary>
    /// Invokes the server extension for the host-authenticated <paramref name="caller"/>. Under a shared
    /// capability policy the caller must be the installing plugin (same identity and policy version), or
    /// the installer's policy must grant <c>kernel.invoke</c> on the caller's plugin id with action
    /// <c>invoke</c>. Without a shared policy the caller is not checked.
    /// </summary>
    public ValueTask<SandboxValue> InvokeServerExtensionAsync(
        DotBoxD.Capabilities.CapabilitySession caller,
        IReadOnlyList<SandboxValue> arguments,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(caller);
        return InvokeServerExtensionCoreAsync(caller, arguments, cancellationToken);
    }

    private async ValueTask<SandboxValue> InvokeServerExtensionCoreAsync(
        DotBoxD.Capabilities.CapabilitySession? caller,
        IReadOnlyList<SandboxValue> arguments,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ThrowIfContainsNullArgument(arguments);
        if (Manifest.RpcEntrypoint is not { } entrypoint)
        {
            throw new InvalidOperationException(
                $"Kernel '{Manifest.PluginId}' is not a server extension (no rpcEntrypoint).");
        }

        AuthorizeServerExtensionCaller(caller);
        await AcquireExecutionGateAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            PluginKernelRevocation.ThrowIfRevoked(IsRevoked);
            var input = BuildRpcInput(entrypoint, arguments);
            var result = await ExecutePreparedAsync(entrypoint, input, cancellationToken).ConfigureAwait(false);
            PluginKernelRevocation.ThrowIfRevoked(IsRevoked);
            return result;
        }
        finally
        {
            _executionGate.Release();
        }
    }

    private void AuthorizeServerExtensionCaller(DotBoxD.Capabilities.CapabilitySession? caller)
    {
        if (_plan.Policy.CapabilityPolicy is { } policy &&
            (caller is null || !InstalledKernelPermissions.CanInvoke(policy, _executionOptions.CapabilitySession!, caller)))
        {
            throw new SandboxRuntimeException(new SandboxError(
                SandboxErrorCode.PermissionDenied,
                "server extension caller is not authorized by the shared capability policy"));
        }
    }

    /// <summary>
    /// Invokes this server extension over the RPC wire codec in one step: decodes the caller arguments from
    /// <paramref name="arguments"/>, converts each to a sandbox value against the verified entrypoint's
    /// parameter types, runs <see cref="InvokeServerExtensionAsync(IReadOnlyList{SandboxValue}, CancellationToken)"/>,
    /// and encodes the result back to bytes. This is the marshalling ceremony every host used to hand-write; the
    /// host keeps only the ownership/authz check (e.g. <see cref="PluginSession.Owns"/>) before calling it. The
    /// result is encoded directly from its sandbox value through the byte-identical wire codec, avoiding an
    /// intermediate <see cref="KernelRpcValue"/> tree. Shared-policy kernels require the caller overload.
    /// </summary>
    public ValueTask<byte[]> InvokeServerExtensionRpcAsync(
        byte[] arguments,
        CancellationToken cancellationToken = default)
        => InvokeServerExtensionRpcCoreAsync(caller: null, arguments, cancellationToken);

    /// <summary>
    /// Wire-codec form of <see cref="InvokeServerExtensionAsync(DotBoxD.Capabilities.CapabilitySession, IReadOnlyList{SandboxValue}, CancellationToken)"/>.
    /// </summary>
    public ValueTask<byte[]> InvokeServerExtensionRpcAsync(
        DotBoxD.Capabilities.CapabilitySession caller,
        byte[] arguments,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(caller);
        return InvokeServerExtensionRpcCoreAsync(caller, arguments, cancellationToken);
    }

    private async ValueTask<byte[]> InvokeServerExtensionRpcCoreAsync(
        DotBoxD.Capabilities.CapabilitySession? caller,
        byte[] arguments,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        var function = _rpcEntrypointFunction ?? throw new InvalidOperationException(
            $"Kernel '{Manifest.PluginId}' is not a server extension (no rpcEntrypoint).");

        cancellationToken.ThrowIfCancellationRequested();
        AuthorizeServerExtensionCaller(caller);
        var rpcArguments = DecodeRpcArguments(arguments, _plan.Budget);
        var callerCount = _rpcCallerArgumentCount;
        if (callerCount < 0)
        {
            throw new SandboxRuntimeException(new SandboxError(
                SandboxErrorCode.ValidationError,
                "server extension entrypoint declares fewer parameters than live settings"));
        }

        if (rpcArguments.Length != callerCount)
        {
            throw RpcArgumentCountMismatch(function.Id, callerCount, rpcArguments.Length);
        }

        var sandboxArguments = rpcArguments.Length == 0
            ? Array.Empty<SandboxValue>()
            : new SandboxValue[rpcArguments.Length];
        for (var i = 0; i < rpcArguments.Length; i++)
        {
            sandboxArguments[i] = ConvertRpcArgument(rpcArguments[i], function.Parameters[i].Type);
        }

        var result = await InvokeServerExtensionCoreAsync(caller, sandboxArguments, cancellationToken).ConfigureAwait(false);
        return KernelRpcBinaryCodec.EncodeValue(result);
    }

    private SandboxValue BuildRpcInput(string entrypoint, IReadOnlyList<SandboxValue> arguments)
    {
        lock (_lifecycleGate)
        {
            var deferredUpdates = _liveStateSync.SynchronizeForInput();
            var input = BuildRpcInputCore(entrypoint, arguments);
            foreach (var update in deferredUpdates)
            {
                _pendingLiveUpdates.Enqueue(update);
            }

            return input;
        }
    }

    private SandboxValue BuildRpcInputCore(string entrypoint, IReadOnlyList<SandboxValue> arguments)
    {
        var function = _rpcEntrypointFunction ?? throw RpcEntrypointNotFound(entrypoint);
        var liveSettings = Manifest.LiveSettings;
        var callerCount = _rpcCallerArgumentCount;
        if (callerCount < 0)
        {
            throw new SandboxRuntimeException(new SandboxError(
                SandboxErrorCode.ValidationError, "server extension entrypoint declares fewer parameters than live settings"));
        }

        if (arguments.Count != callerCount)
        {
            throw RpcArgumentCountMismatch(entrypoint, callerCount, arguments.Count);
        }

        if (function.Parameters.Count == 0)
        {
            return SandboxValue.Unit;
        }

        if (function.Parameters.Count == 1)
        {
            return callerCount == 1 ? arguments[0] : Value.ToSandboxValue(liveSettings[0]);
        }

        var values = new SandboxValue[function.Parameters.Count];
        for (var i = 0; i < callerCount; i++)
        {
            values[i] = arguments[i];
        }

        if (liveSettings.Count > 0)
        {
            Value.CopySandboxValues(liveSettings, values, callerCount);
        }

        return SandboxValue.FromOwnedList(values, values[0].Type);
    }

    private static void ThrowIfContainsNullArgument(IReadOnlyList<SandboxValue> arguments)
    {
        for (var i = 0; i < arguments.Count; i++)
        {
            if (arguments[i] is null)
            {
                throw new ArgumentException("Server extension arguments cannot contain null values.", nameof(arguments));
            }
        }
    }

    private static SandboxFunction? FindRpcEntrypoint(PluginPackage package)
    {
        if (package.Manifest.RpcEntrypoint is not { } entrypoint)
        {
            return null;
        }

        foreach (var function in package.Module.Functions)
        {
            if (function.IsEntrypoint && string.Equals(function.Id, entrypoint, StringComparison.Ordinal))
            {
                return function;
            }
        }

        return null;
    }

    private static KernelRpcValue[] DecodeRpcArguments(byte[] arguments, ResourceLimits limits)
    {
        try
        {
            return KernelRpcBinaryCodec.DecodeArguments(arguments, limits);
        }
        catch (FormatException ex)
        {
            throw RpcInvalidInput(ex.Message);
        }
    }

    private static SandboxValue ConvertRpcArgument(KernelRpcValue value, SandboxType expectedType)
    {
        try
        {
            return KernelRpcValueConverter.ToSandboxValue(value, expectedType);
        }
        catch (FormatException ex)
        {
            throw RpcInvalidInput(ex.Message);
        }
    }

    private static SandboxRuntimeException RpcEntrypointNotFound(string entrypoint)
        => new(new SandboxError(
            SandboxErrorCode.ValidationError,
            $"server extension entrypoint '{entrypoint}' was not found"));

    private static SandboxRuntimeException RpcInvalidInput(string message)
        => new(new SandboxError(SandboxErrorCode.InvalidInput, message));

    private static SandboxRuntimeException RpcArgumentCountMismatch(string entrypoint, int expected, int actual)
        => new(new SandboxError(
            SandboxErrorCode.InvalidInput,
            $"server extension entrypoint '{entrypoint}' expects {expected} argument(s) but received {actual}"));
}
