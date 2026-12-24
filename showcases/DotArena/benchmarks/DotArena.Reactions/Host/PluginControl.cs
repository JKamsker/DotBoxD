using DotArena.Contracts.Ipc;
using DotArena.Server.Plugins.Hosting;
using DotBoxD.Plugins;
using DotBoxD.Plugins.Json;

namespace DotArena.Reactions.Host;

/// <summary>
/// The control plane for the one plugin: installs what it sends under the game's capability policy and connects its
/// subscription. The game's own version (<c>ArenaControlService</c>) adds the per-plugin limits.
/// </summary>
internal sealed class PluginControl(
    PluginServer server, PluginSession session, PluginGrants grants, SandboxBudget budget, IPluginEventCallback callback)
    : IArenaPluginControlService
{
    private readonly TaskCompletionSource _ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _shutdown = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Completes when the plugin has installed everything and waits for events.</summary>
    public Task Ready => _ready.Task;

    public void Shutdown() => _shutdown.TrySetResult();

    public ValueTask<string> InstallPluginAsync(string packageJson, CancellationToken ct = default)
        => throw new NotSupportedException("The benchmark has no hooks.");

    public async ValueTask<string> InstallSubscriptionAsync(string packageJson, CancellationToken ct = default)
    {
        var options = new WireOptions { LocalPush = callback.OnEventAsync, LocalPushTimeout = Timeout.InfiniteTimeSpan };
        var package = PluginPackageJsonSerializer.Import(packageJson);
        var kernel = await session.InstallAndWireAsync(
            package, k => server.WireSubscription(k, options), policy: _ => PolicyFor(package), cancellationToken: ct);
        return kernel.CallbackSubscriptionId ?? kernel.Manifest.PluginId;
    }

    public async ValueTask<string> InstallServerExtensionAsync(string packageJson, CancellationToken ct = default)
    {
        var package = PluginPackageJsonSerializer.Import(packageJson);
        return (await session.InstallServerExtensionAsync(package, PolicyFor(package), ct)).Manifest.PluginId;
    }

    public ValueTask<byte[]> InvokeServerExtensionAsync(string pluginId, byte[] arguments, CancellationToken ct = default)
        => session.TryGetOwned(pluginId, out var kernel)
            ? kernel.InvokeServerExtensionRpcAsync(arguments, ct)
            : throw new InvalidOperationException("Server extension is not owned by this plugin session.");

    public ValueTask UpdateSettingsAsync(string pluginId, LiveSettingUpdate[] updates, bool atomic = false, CancellationToken ct = default)
        => throw new NotSupportedException("The benchmark has no settings.");

    public async ValueTask HoldUntilShutdownAsync(CancellationToken ct = default)
    {
        _ready.TrySetResult();
        await _shutdown.Task.WaitAsync(ct);
    }

    private DotBoxD.Kernels.SandboxPolicy PolicyFor(PluginPackage package)
        => ArenaPolicy.For(grants, server.GetRequiredCapabilities(package), budget);
}
