using DotBoxD.Services.Attributes;

namespace DotArena.Contracts.Ipc;

/// <summary>
/// The DotBoxD install/lifecycle control plane the generated plugin facade drives (<c>Setup</c> replay,
/// <c>StartAsync</c>, live settings, hold). Plugins do not call it directly. DotArena-specific registration lives
/// on <see cref="IArenaPluginRegistry"/>, which the host provides on the same connection.
/// </summary>
[RpcService]
public interface IArenaPluginControlService : DotBoxD.Plugins.IServerExtensionWireClient
{
    ValueTask<string> InstallPluginAsync(string packageJson, CancellationToken ct = default);

    ValueTask<string> InstallSubscriptionAsync(string packageJson, CancellationToken ct = default);

    ValueTask<string> InstallServerExtensionAsync(string packageJson, CancellationToken ct = default);

    ValueTask UpdateSettingsAsync(
        string pluginId,
        LiveSettingUpdate[] updates,
        bool atomic = false,
        CancellationToken ct = default);

    ValueTask HoldUntilShutdownAsync(CancellationToken ct = default);
}
