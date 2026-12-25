using System.Reflection;
using DotBoxD.Kernels.Model;
using DotBoxD.Kernels.PluginIpc.Server.Abstractions;
using DotBoxD.Kernels.Sandbox;
using DotBoxD.Kernels.Tests._TestSupport;
using DotBoxD.Plugins.Kernel;
using DotBoxD.Plugins.Runtime.Lifecycle;

namespace DotBoxD.Kernels.Tests.Plugins.LiveSettings;

public sealed class PluginTypedLiveSettingViewTests
{
    [Fact]
    public async Task Stale_class_typed_view_does_not_overwrite_newer_view_on_input_sync()
    {
        var messages = new InMemoryPluginMessageSink();
        var server = PluginAddendumTestPolicies.CreateServer(messages);
        await server.InstallAsync(FireDamagePluginPackage.Create());
        server.Hooks.On<DamageEvent>().Use<FireDamageKernel>();

        var primary = server.Kernels.Get<FireDamageKernel>("fire-damage");
        _ = server.Kernels.Get<AlternateFireDamageSettings>("fire-damage");

        primary.Value.MinDamage = 250;
        await server.Hooks.PublishAsync(new DamageEvent("fire", 120, "player-1"));

        Assert.Empty(messages.Messages);
        Assert.Equal(250, primary.Kernel.Value.Get<int>("MinDamage"));
    }

    [Fact]
    public async Task Overlapping_updates_of_two_views_leave_views_and_store_in_step()
    {
        var timeout = TimeSpan.FromSeconds(5);
        var server = PluginAddendumTestPolicies.CreateServer();
        await server.InstallAsync(FireDamagePluginPackage.Create());
        server.Hooks.On<DamageEvent>().Use<FireDamageKernel>();
        var assigned = server.Kernels.Get<PausingFireDamageSettings>("fire-damage");
        assigned.UpdateMode = LiveUpdateMode.AsyncSet;
        assigned.Value.MinDamage = 300;
        assigned.Value.PauseNextRead();
        try
        {
            // The first view's update has read 300 and waits, while another view commits 200.
            var publish = server.Hooks.PublishAsync(new DamageEvent("fire", 1, "player-1")).AsTask();
            await publish.WaitAsync(timeout);
            await assigned.Value.ReadStarted.WaitAsync(timeout);
            var other = server.Kernels.Get<AlternateFireDamageSettings>("fire-damage");
            await other.ModifyAsync(state => state.MinDamage = 200).AsTask().WaitAsync(timeout);
            Assert.Equal(200, assigned.Value.MinDamage);
        }
        finally
        {
            assigned.Value.Resume();
        }

        await assigned.FlushUpdatesAsync().AsTask().WaitAsync(timeout);

        Assert.Equal(300, assigned.Kernel.Value.Get<int>("MinDamage"));
        Assert.Equal(300, assigned.Value.MinDamage);
        Assert.Equal(300, server.Kernels.Get<AlternateFireDamageSettings>("fire-damage").Value.MinDamage);
    }

    [Fact]
    public async Task Update_that_reads_a_view_in_the_middle_of_a_commit_leaves_view_and_store_in_step()
    {
        var timeout = TimeSpan.FromSeconds(5);
        var server = PluginAddendumTestPolicies.CreateServer();
        await server.InstallAsync(FireDamagePluginPackage.Create());
        var view = server.Kernels.Get<PausingFireDamageSettings>("fire-damage");
        view.UpdateMode = LiveUpdateMode.AsyncSet;
        var update = Assert.Single(SyncRegistry(view.Kernel).SynchronizeForInput());
        view.Value.PauseNextWrite();
        Task commit;
        Task push;
        try
        {
            // The commit has stored 200 and is about to write it to the view, which still holds 100.
            commit = Task.Run(() => view.Kernel.ModifySettingsAsync(
                new Dictionary<string, object?> { ["MinDamage"] = 200 }).AsTask());
            await view.Value.WriteStarted.WaitAsync(timeout);
            view.Value.PauseNextRead();
            push = Task.Run(update);
            await view.Value.ReadStarted.WaitAsync(timeout);
        }
        finally
        {
            view.Value.Resume();
        }

        await Task.WhenAll(commit, push).WaitAsync(timeout);

        Assert.Equal(view.Kernel.Value.Get<int>("MinDamage"), view.Value.MinDamage);
    }

    // No public API runs a deferred update at a chosen moment.
    private static LiveStateSyncRegistry SyncRegistry(InstalledKernel kernel)
        => (LiveStateSyncRegistry)typeof(InstalledKernel)
            .GetField("_liveStateSync", BindingFlags.Instance | BindingFlags.NonPublic)!
            .GetValue(kernel)!;

    [Fact]
    public async Task View_receives_the_committed_form_of_its_own_value()
    {
        var server = PluginAddendumTestPolicies.CreateServer();
        await server.InstallAsync(FireDamagePluginPackage.Create());
        server.Hooks.On<DamageEvent>().Use<FireDamageKernel>();
        var kernel = server.Kernels.Get<FireDamageKernel>("fire-damage");

        kernel.Value.DamageType = null!;
        await server.Hooks.PublishAsync(new DamageEvent("fire", 1, "player-1"));

        Assert.Equal("", kernel.Kernel.Value.Get<string>("DamageType"));
        Assert.Equal("", kernel.Value.DamageType);
    }

    [Fact]
    public async Task Class_typed_view_without_parameterless_constructor_fails_closed()
    {
        var server = PluginAddendumTestPolicies.CreateServer();
        await server.InstallAsync(FireDamagePluginPackage.Create());

        var ex = Assert.Throws<SandboxValidationException>(() =>
            server.Kernels.Get<ConstructorOnlyFireDamageSettings>("fire-damage"));

        Assert.Contains(ex.Diagnostics, d => d.Code == "DBXK020");
        Assert.Contains(
            "must be non-abstract and expose a parameterless constructor",
            ex.Message,
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task Installed_kernel_exposes_typed_live_setting_view_without_registry_lookup()
    {
        var messages = new InMemoryPluginMessageSink();
        var server = PluginAddendumTestPolicies.CreateServer(messages);
        var installed = await server.InstallAsync(FireDamagePluginPackage.Create());
        server.Hooks.On<DamageEvent>().Use<FireDamageKernel>();

        var typed = installed.As<FireDamageKernel>();

        typed.Value.MinDamage = 250;
        await server.Hooks.PublishAsync(new DamageEvent("fire", 120, "player-1"));

        Assert.Empty(messages.Messages);
        Assert.Same(installed, typed.Kernel);
        Assert.Equal(250, installed.Value.Get<int>("MinDamage"));
    }

    [Fact]
    public async Task Revoked_interface_typed_view_rejects_setting_mutation()
    {
        var server = PluginAddendumTestPolicies.CreateServer();
        var installed = await server.InstallAsync(FireDamagePluginPackage.Create());
        var settings = installed.As<IFireDamageSettings>();

        Assert.True(server.Uninstall("fire-damage"));

        var ex = Assert.Throws<SandboxRuntimeException>(
            () => settings.Value.MinDamage = 250);

        Assert.Equal(SandboxErrorCode.PolicyDenied, ex.Error.Code);
        Assert.Equal(100, installed.Value.Get<int>("MinDamage"));
    }

    private sealed class AlternateFireDamageSettings
    {
        [LiveSetting]
        public string DamageType { get; set; } = "fire";

        [LiveSetting]
        public int MinDamage { get; set; } = 100;
    }

    private sealed class ConstructorOnlyFireDamageSettings(string damageType)
    {
        [LiveSetting]
        public string DamageType { get; set; } = damageType;

        [LiveSetting]
        public int MinDamage { get; set; } = 100;
    }
}
