using DotArena.Contracts.Ipc;
using DotArena.Server.Operator;
using DotArena.Server.Plugins.Hosting;
using DotArena.Server.Plugins.Services;
using DotBoxD.Plugins;
using DotBoxD.Plugins.Indexing;

namespace DotArena.Tests.Server.Security;

// What a plugin installs or stores on the host is sized to what the real plugins need, and failed attempts count.
public sealed class InstallLimitTests
{
    [Fact]
    public async Task Oversized_packages_are_rejected_before_they_are_parsed()
    {
        using var server = PluginServer.Create();
        var (control, metrics) = Control(server);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(
            () => control.InstallPluginAsync(new string(' ', new ArenaLimits().MaxPackageChars + 1)).AsTask());

        Assert.Contains("larger than", error.Message, StringComparison.Ordinal);
        Assert.Equal(1, metrics.DenialCount);
    }

    [Fact]
    public async Task Failed_install_attempts_count_toward_the_session_cap()
    {
        using var server = PluginServer.Create();
        var (control, _) = Control(server);
        var limits = new ArenaLimits();
        for (var i = 0; i < limits.MaxInstallAttemptsPerSession; i++)
        {
            await Assert.ThrowsAnyAsync<Exception>(() => control.InstallSubscriptionAsync("{").AsTask());
        }

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => control.InstallSubscriptionAsync("{").AsTask());
        Assert.Contains("install attempts", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Live_setting_updates_are_capped_in_count_and_size_before_they_are_stored()
    {
        using var server = PluginServer.Create();
        var (control, _) = Control(server);
        var limits = new ArenaLimits();

        var tooLong = new LiveSettingUpdate("name", new string('x', limits.MaxLiveSettingChars + 1));
        var tooMany = Enumerable.Range(0, limits.MaxLiveSettingsPerPackage + 1).Select(i => new LiveSettingUpdate("s" + i, "1")).ToArray();

        await Assert.ThrowsAsync<InvalidOperationException>(() => control.UpdateSettingsAsync("kernel", [tooLong]).AsTask());
        await Assert.ThrowsAsync<InvalidOperationException>(() => control.UpdateSettingsAsync("kernel", tooMany).AsTask());
    }

    private static (ArenaControlService Control, ArenaMetrics Metrics) Control(PluginServer server)
    {
        var metrics = new ArenaMetrics();
        var limits = new ArenaLimits();
        var wiring = new KernelWiring(server, new EventIndexRegistry(), callback: null, limits.EventPushTimeout);
        var control = new ArenaControlService(server, server.CreateSession(), new PluginGrants("perks", [DotArena.Contracts.ArenaCapabilities.PerkOffer]), wiring, limits, metrics, new KernelOwners());
        return (control, metrics);
    }
}
