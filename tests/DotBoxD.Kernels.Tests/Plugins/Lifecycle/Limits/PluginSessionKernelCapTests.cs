using DotBoxD.Kernels.Tests.Plugins.Rpc;
using DotBoxD.Plugins;
using DotBoxD.Plugins.Json;
using static DotBoxD.Kernels.Tests.Plugins.Lifecycle.Limits.SessionLimitTestPackages;

namespace DotBoxD.Kernels.Tests.Plugins.Lifecycle.Limits;

// PluginSessionOptions.MaxOwnedKernels bounds how many kernels one session (one plugin connection) owns at once.
public sealed class PluginSessionKernelCapTests
{
    private static readonly PluginSessionOptions CapOfTwo = new() { MaxOwnedKernels = 2 };

    [Fact]
    public async Task Install_past_the_cap_is_refused_before_the_package_is_validated()
    {
        using var server = CreateServer();
        using var session = server.CreateSession(CapOfTwo);
        await session.InstallAsync(Event("a"));
        await session.InstallAsync(Event("b"));

        // A malformed package would fail validation with DBXK011; DBXK068 means nothing was validated or compiled.
        Assert.Equal("DBXK068", await RefusalCode(() => session.InstallAsync(Malformed())));
        Assert.Equal("DBXK068", await RefusalCode(() => session.InstallAsync(Event("c"))));
        Assert.Equal("DBXK068", await RefusalCode(() => session.InstallStagedAsync(Event("c"))));
        Assert.Equal("DBXK068", await RefusalCode(() => session.InstallAndWireAsync(Event("c"), static _ => { })));
        Assert.Equal("DBXK068", await RefusalCode(() => session.InstallServerExtensionAsync(RpcKernelTestPackages.MonsterKiller())));
        Assert.Equal("DBXK068", await RefusalCode(() => session.InstallJsonAsync(PluginPackageJsonSerializer.Export(Event("c")))));

        Assert.Equal(2, server.Kernels.Snapshot().Count);
        Assert.False(session.Owns("c"));
    }

    [Fact]
    public async Task Replacing_an_owned_id_is_allowed_at_the_cap()
    {
        using var server = CreateServer();
        using var session = server.CreateSession(CapOfTwo);
        await session.InstallAsync(Event("a"));
        await session.InstallAsync(Event("b"));

        await session.InstallAsync(Event("a"));
        await session.InstallAndWireAsync(Event("b"), static _ => { });
        session.Promote(await session.InstallStagedAsync(Event("a")));
        var current = await session.InstallAsync(Event("a"));

        Assert.Same(current, server.Kernels.Get("a"));
        Assert.Equal(2, OwnedInstallIds(session).Length);
        Assert.Equal(2, server.Kernels.Snapshot().Count);
    }

    [Fact]
    public async Task Server_extension_replacement_is_allowed_at_the_cap()
    {
        using var server = PluginServer.Create(
            configureHost: RpcKernelTestPackages.AddKillBinding,
            defaultPolicy: RpcKernelTestPackages.KillPolicy());
        using var session = server.CreateSession(new PluginSessionOptions { MaxOwnedKernels = 1 });
        await session.InstallServerExtensionAsync(RpcKernelTestPackages.MonsterKiller());

        var replaced = await session.InstallServerExtensionAsync(RpcKernelTestPackages.MonsterKiller());

        Assert.Same(replaced, Assert.Single(server.Kernels.Snapshot()));
        Assert.Equal("DBXK068", await RefusalCode(() => session.InstallAsync(Event("fire-damage"))));
    }

    [Fact]
    public async Task A_staged_replacement_may_exceed_the_cap_by_one_until_it_is_promoted()
    {
        using var server = CreateServer();
        using var session = server.CreateSession(CapOfTwo);
        await session.InstallAsync(Event("a"));
        await session.InstallAsync(Event("b"));

        var stagedA = await session.InstallStagedAsync(Event("a"));
        Assert.Equal(3, OwnedInstallIds(session).Length);

        // While one staged replacement is pending, neither another staged replacement nor a new id gets in.
        Assert.Equal("DBXK068", await RefusalCode(() => session.InstallStagedAsync(Event("b"))));
        Assert.Equal("DBXK068", await RefusalCode(() => session.InstallStagedAsync(Event("a"))));
        Assert.Equal("DBXK068", await RefusalCode(() => session.InstallAsync(Event("c"))));

        session.Promote(stagedA);
        Assert.Equal(2, OwnedInstallIds(session).Length);
        session.Promote(await session.InstallStagedAsync(Event("b")));
        Assert.Equal(2, server.Kernels.Snapshot().Count);
    }

    [Fact]
    public async Task Uninstall_frees_a_slot()
    {
        using var server = CreateServer();
        using var session = server.CreateSession(new PluginSessionOptions { MaxOwnedKernels = 1 });
        await session.InstallAsync(Event("a"));
        Assert.Equal("DBXK068", await RefusalCode(() => session.InstallAsync(Event("b"))));

        Assert.True(session.Uninstall("a"));
        await session.InstallAsync(Event("b"));

        Assert.True(session.Owns("b"));
    }

    [Fact]
    public async Task A_kernel_the_host_removes_frees_its_slot()
    {
        using var server = CreateServer();
        using var session = server.CreateSession(new PluginSessionOptions { MaxOwnedKernels = 1 });
        var first = await session.InstallAsync(Event("a"));

        Assert.True(server.Uninstall("a"));
        var second = await session.InstallAsync(Event("b"));
        second.Revoke();
        await session.InstallAsync(Event("c"));

        Assert.True(first.IsRevoked);
        Assert.Equal([server.Kernels.Get("c").InstallId], OwnedInstallIds(session));
    }

    [Fact]
    public async Task Pruning_without_limits_drops_ids_removed_by_other_paths()
    {
        using var server = CreateServer();
        using var session = server.CreateSession();
        await session.InstallAsync(Event("a"));
        var b = await session.InstallAsync(Event("b"));

        Assert.True(server.Uninstall("a"));
        b.Revoke();
        await session.InstallAsync(Event("c"));

        Assert.Equal([server.Kernels.Get("c").InstallId], OwnedInstallIds(session));
    }

    [Fact]
    public async Task Without_options_a_session_is_unlimited()
    {
        using var server = CreateServer();
        using var session = server.CreateSession();

        for (var i = 0; i < 8; i++)
        {
            await session.InstallAsync(Event("id-" + i.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        }

        Assert.Equal(8, OwnedInstallIds(session).Length);
        Assert.Equal("DBXK011", await RefusalCode(() => session.InstallAsync(Malformed())));
    }

    [Fact]
    public async Task Server_default_options_apply_to_sessions_created_without_options()
    {
        using var server = CreateServer(new PluginSessionOptions { MaxOwnedKernels = 1 });
        using var defaulted = server.CreateSession();
        using var explicitUnlimited = server.CreateSession(new PluginSessionOptions());

        await defaulted.InstallAsync(Event("a"));
        Assert.Equal("DBXK068", await RefusalCode(() => defaulted.InstallAsync(Event("b"))));

        await explicitUnlimited.InstallAsync(Event("c"));
        await explicitUnlimited.InstallAsync(Event("d"));
        Assert.True(explicitUnlimited.Owns("d"));
    }

    [Fact]
    public async Task Zero_refuses_every_install_and_negative_limits_are_rejected()
    {
        using var server = CreateServer();
        using var session = server.CreateSession(new PluginSessionOptions { MaxOwnedKernels = 0 });

        Assert.Equal("DBXK068", await RefusalCode(() => session.InstallAsync(Event("a"))));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PluginSessionOptions { MaxOwnedKernels = -1 });
        Assert.Throws<ArgumentOutOfRangeException>(() => new PluginSessionOptions { MaxInstallAttempts = -1 });
        Assert.Throws<ArgumentNullException>(() => server.CreateSession((PluginSessionOptions)null!));
    }
}
