using System.Diagnostics;
using DotArena.Contracts.Ipc;
using DotArena.Server.Operator;
using DotArena.Server.Plugins.Hosting;
using DotBoxD.Plugins;
using DotBoxD.Plugins.Json;
using DotBoxD.Plugins.Kernel;

namespace DotArena.Server.Plugins.Services;

/// <summary>
/// The DotBoxD control plane for ONE plugin connection. Every package arrives as opaque IR, is installed through
/// this connection's <see cref="PluginSession"/> (so ownership and unload-on-disconnect are automatic), and gets
/// the least-privilege policy computed from the plugin's grants. A package whose IR needs a capability the plugin
/// is not granted fails to install, and that denial is shown to the operator.
/// </summary>
internal sealed class ArenaControlService(
    PluginServer server,
    PluginSession session,
    PluginGrants grants,
    KernelWiring wiring,
    ArenaLimits limits,
    ArenaMetrics metrics,
    KernelOwners owners) : IArenaPluginControlService
{
    private readonly TaskCompletionSource _shutdown = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly PluginCounters _counters = metrics.For(grants.PluginName);
    private readonly long _hostTicksAtStart = Interlocked.Read(ref metrics.For(grants.PluginName).HostCallTicks);
    private readonly long _denialsAtStart = Interlocked.Read(ref metrics.For(grants.PluginName).Denials);
    private readonly SemaphoreSlim _extensionSlots = new(limits.MaxConcurrentExtensionCalls, limits.MaxConcurrentExtensionCalls);
    private readonly List<InstalledKernel> _kernels = [];
    private int _reserved;
    private int _attempts;
    private int _hooks;
    private long _installTicks;

    /// <summary>
    /// Total cost this session put on the host, for the cost guard: the sandbox time and failed runs of every kernel
    /// it installed, plus the host time spent on its installs and on serving its direct world calls. A call the host
    /// refused (no capability, over a rate limit) counts as a failed run: each one still costs a dispatch, a log line
    /// and an exception, so a plugin cannot spend the host's time for free by only making calls that fail.
    /// </summary>
    public (TimeSpan Time, long Failures) Usage
    {
        get
        {
            lock (_kernels)
            {
                var hostTicks = Interlocked.Read(ref _counters.HostCallTicks) - _hostTicksAtStart;
                var time = Stopwatch.GetElapsedTime(0, hostTicks + Interlocked.Read(ref _installTicks));
                var failures = Interlocked.Read(ref _counters.Denials) - _denialsAtStart;
                foreach (var kernel in _kernels)
                {
                    var usage = kernel.Usage;
                    time += usage.ExecutionTime;
                    failures += usage.Failures;
                }

                return (time, failures);
            }
        }
    }

    /// <summary>Releases the plugin's <see cref="HoldUntilShutdownAsync"/> so it exits gracefully.</summary>
    public void SignalShutdown() => _shutdown.TrySetResult();

    public ValueTask<string> InstallPluginAsync(string packageJson, CancellationToken ct = default)
    {
        // Hooks compute perks inside the tick, so only a configured perk provider may install one.
        if (!grants.Allows(ArenaCapabilities.PerkOffer))
        {
            metrics.Deny(grants.PluginName, "install hook", $"capability '{ArenaCapabilities.PerkOffer}' not granted");
            throw new UnauthorizedAccessException($"capability '{ArenaCapabilities.PerkOffer}' is not granted for installing hooks.");
        }

        return InstallAsync(packageJson, "hook", limits.Hook, wiring.WireHook, wiring.ValidateHookRoute, ct);
    }

    public ValueTask<string> InstallSubscriptionAsync(string packageJson, CancellationToken ct = default)
        => InstallAsync(packageJson, "subscription", limits.Subscription, wiring.WireSubscription, wiring.ValidateSubscriptionRoute, ct);

    public async ValueTask<string> InstallServerExtensionAsync(string packageJson, CancellationToken ct = default)
    {
        Reserve("server extension", packageJson);
        var started = Stopwatch.GetTimestamp();
        InstalledKernel? kernel = null;
        try
        {
            var package = Import(packageJson, "server extension");
            var policy = PolicyFor(package, "server extension", limits.Extension);
            kernel = await Guard("install server extension", () => session.InstallServerExtensionAsync(package, policy, ct)).ConfigureAwait(false);
        }
        finally
        {
            Settle(kernel, started, "server extension");
        }

        Interlocked.Increment(ref _counters.InstalledKernels);
        metrics.Lifecycle.Add($"{grants.PluginName}: installed server extension '{kernel.Manifest.PluginId}'");
        return kernel.Manifest.PluginId;
    }

    public async ValueTask<byte[]> InvokeServerExtensionAsync(string pluginId, byte[] arguments, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        if (arguments.Length > limits.MaxExtensionArgumentBytes)
        {
            metrics.Deny(grants.PluginName, "invoke server extension", $"arguments larger than {limits.MaxExtensionArgumentBytes} bytes");
            throw new InvalidOperationException("Server extension arguments are too large.");
        }

        if (pluginId is not { Length: > 0 and <= 128 } || !session.TryGetOwned(pluginId, out var kernel))
        {
            // The id is plugin-supplied: it is logged trimmed and never echoed back.
            metrics.Deny(grants.PluginName, "invoke " + ArenaMetrics.Trim(pluginId ?? string.Empty), "server extension is not owned by this session");
            throw new InvalidOperationException("Server extension is not owned by this plugin session.");
        }

        // At most a few runs per plugin execute at once, so one plugin cannot occupy the host's threads.
        using var caller = CallerContext.Enter(grants);
        await _extensionSlots.WaitAsync(ct).ConfigureAwait(false);
        var started = Stopwatch.GetTimestamp();
        try
        {
            var result = await kernel.InvokeServerExtensionRpcAsync(arguments, ct).ConfigureAwait(false);
            Interlocked.Add(ref _counters.ExtensionResultBytes, result.Length);
            return result;
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            metrics.Fault(grants.PluginName + " extension " + pluginId, ex.Message);
            throw;
        }
        finally
        {
            _extensionSlots.Release();
            Interlocked.Increment(ref _counters.ExtensionCalls);
            Interlocked.Add(ref _counters.ExtensionArgBytes, arguments.Length);
            Interlocked.Add(ref _counters.ExtensionHostTicks, Stopwatch.GetTimestamp() - started);
        }
    }

    public ValueTask UpdateSettingsAsync(string pluginId, LiveSettingUpdate[] updates, bool atomic = false, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(updates);
        // A setting value is kept in host memory until the next update, so its size is capped before it is stored.
        if (updates.Length > limits.MaxLiveSettingsPerPackage ||
            updates.Any(u => u.Name is not { Length: > 0 and <= 128 } || (u.Value?.Length ?? 0) > limits.MaxLiveSettingChars))
        {
            metrics.Deny(grants.PluginName, "update settings", "too many settings or a value too large");
            throw new InvalidOperationException("Live settings rejected: too many settings or a value too large.");
        }

        var values = updates.ToDictionary(u => u.Name, u => (object?)u.Value, StringComparer.Ordinal);
        return session.UpdateSettingsAsync(pluginId, values, atomic, ct);
    }

    public async ValueTask HoldUntilShutdownAsync(CancellationToken ct = default)
        => await _shutdown.Task.WaitAsync(ct).ConfigureAwait(false);

    private async ValueTask<string> InstallAsync(
        string packageJson,
        string kind,
        SandboxBudget budget,
        Action<InstalledKernel> wire,
        Action<PluginPackage> validate,
        CancellationToken ct)
    {
        Reserve(kind, packageJson);
        var started = Stopwatch.GetTimestamp();
        InstalledKernel? kernel = null;
        try
        {
            var package = Import(packageJson, kind);
            var policy = PolicyFor(package, kind, budget);
            kernel = await Guard("install " + kind, () => session.InstallAndWireAsync(
                package, wire, policy: _ => policy, validate: validate, ct)).ConfigureAwait(false);
        }
        finally
        {
            Settle(kernel, started, kind);
        }

        Interlocked.Increment(ref _counters.InstalledKernels);
        metrics.Lifecycle.Add($"{grants.PluginName}: installed {kind} '{kernel.Manifest.PluginId}'");
        return kernel.CallbackSubscriptionId ?? kernel.Manifest.PluginId;
    }

    // Takes a kernel slot before any parsing, so concurrent installs cannot overshoot the cap, and counts the
    // attempt: failed installs still cost a parse and a validation, so they are capped too.
    private void Reserve(string kind, string packageJson)
    {
        ArgumentNullException.ThrowIfNull(packageJson);
        string? rejection = null;
        lock (_kernels)
        {
            if (++_attempts > limits.MaxInstallAttemptsPerSession)
            {
                rejection = $"session already made {limits.MaxInstallAttemptsPerSession} install attempts";
            }
            else if (packageJson.Length > limits.MaxPackageChars)
            {
                rejection = $"package is larger than {limits.MaxPackageChars} characters";
            }
            else if (_kernels.Count + _reserved >= limits.MaxKernelsPerSession)
            {
                rejection = $"session already has {limits.MaxKernelsPerSession} kernels installed";
            }
            else if (kind == "hook" && _hooks >= limits.MaxHooksPerSession)
            {
                rejection = $"session already has {limits.MaxHooksPerSession} hooks installed";
            }
            else
            {
                _reserved++;
                _hooks += kind == "hook" ? 1 : 0;
            }
        }

        if (rejection is not null)
        {
            metrics.Deny(grants.PluginName, "install " + kind, rejection);
            throw new InvalidOperationException("Install rejected: " + rejection + ".");
        }
    }

    // Install time (parse, validation, preparation) counts toward the plugin's cost, whether or not it succeeded.
    private void Settle(InstalledKernel? kernel, long started, string kind)
    {
        Interlocked.Add(ref _installTicks, Stopwatch.GetTimestamp() - started);
        lock (_kernels)
        {
            _reserved--;
            _hooks -= kernel is null && kind == "hook" ? 1 : 0;
            if (kernel is not null)
            {
                _kernels.Add(kernel);
            }
        }

        // Only a kernel that was actually installed makes its id this plugin's: a refused package claims nothing.
        if (kernel is not null)
        {
            owners.TryClaimId(kernel.Manifest.PluginId, grants.PluginName);
        }
    }

    // Parses the package and rejects shapes no real plugin needs before validation and compilation spend time on it.
    private PluginPackage Import(string packageJson, string kind)
    {
        var package = PluginPackageJsonSerializer.Import(packageJson);
        var rejection = package.Module.Functions.Count > limits.MaxFunctionsPerPackage
            ? $"package has more than {limits.MaxFunctionsPerPackage} functions"
            : package.Manifest.LiveSettings.Count > limits.MaxLiveSettingsPerPackage
                ? $"package declares more than {limits.MaxLiveSettingsPerPackage} live settings"
                : package.Manifest.PluginId is not { Length: > 0 and <= 128 }
                    ? "its kernel id is empty or longer than 128 characters"
                    : !owners.MayInstall(package.Manifest.PluginId, grants.PluginName)
                        ? "its kernel id is not available to this plugin"
                        : null;
        if (rejection is not null)
        {
            metrics.Deny(grants.PluginName, "install " + kind, rejection);
            throw new InvalidOperationException("Install rejected: " + rejection + ".");
        }

        return package;
    }

    private DotBoxD.Kernels.SandboxPolicy PolicyFor(PluginPackage package, string kind, SandboxBudget budget)
    {
        var required = server.GetRequiredCapabilities(package);
        foreach (var missing in ArenaPolicy.Missing(grants, required))
        {
            metrics.Deny(grants.PluginName, $"install {kind} '{package.Manifest.PluginId}'", $"capability '{missing}' not granted");
        }

        return ArenaPolicy.For(grants, required, budget);
    }

    private async ValueTask<InstalledKernel> Guard(string operation, Func<ValueTask<InstalledKernel>> install)
    {
        try
        {
            return await install().ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            metrics.Fault($"{grants.PluginName} {operation}", ex.Message);
            throw;
        }
    }
}
