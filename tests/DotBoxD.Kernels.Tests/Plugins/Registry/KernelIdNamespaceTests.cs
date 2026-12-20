using DotBoxD.Kernels.Model;
using DotBoxD.Kernels.Tests._TestSupport;
using DotBoxD.Kernels.Tests.Plugins.Rpc;
using DotBoxD.Plugins;
using DotBoxD.Plugins.Kernel;

namespace DotBoxD.Kernels.Tests.Plugins;

/// <summary>
/// A host-assigned kernel id namespace per session: sessions in different namespaces can install the same plugin ids
/// without meeting, so a plugin that installs first cannot take the ids of one that has not installed yet.
/// </summary>
public sealed class KernelIdNamespaceTests
{
    private const string FireDamage = "fire-damage";

    [Fact]
    public async Task A_plugin_that_installs_first_cannot_take_the_ids_of_a_plugin_in_another_namespace()
    {
        using var server = PluginAddendumTestPolicies.CreateServer();
        using var hostile = server.CreateSession(new PluginSessionOptions { KernelIdNamespace = "bots" });
        using var owner = server.CreateSession(new PluginSessionOptions { KernelIdNamespace = "perks" });

        var squatter = await hostile.InstallAsync(FireDamagePluginPackage.Create());
        var kernel = await owner.InstallAsync(FireDamagePluginPackage.Create());

        Assert.False(squatter.IsRevoked);
        Assert.False(kernel.IsRevoked);
        Assert.Equal("perks", kernel.KernelIdNamespace);
        Assert.True(server.Kernels.TryGet("perks", FireDamage, out var resolved));
        Assert.Same(kernel, resolved);
        Assert.True(server.Kernels.TryGet("bots", FireDamage, out var other));
        Assert.Same(squatter, other);
        Assert.False(server.Kernels.TryGet(null, FireDamage, out _));
        // An id two namespaces hold names no single kernel without a namespace.
        Assert.False(server.Kernels.TryGet(FireDamage, out _));
        Assert.Throws<KeyNotFoundException>(() => server.Kernels.Get(FireDamage));
        Assert.Same(kernel, server.Kernels.Get("perks", FireDamage));
    }

    [Fact]
    public async Task A_session_reads_updates_and_uninstalls_only_within_its_namespace()
    {
        using var server = PluginAddendumTestPolicies.CreateServer();
        using var a = server.CreateSession(new PluginSessionOptions { KernelIdNamespace = "a" });
        using var b = server.CreateSession(new PluginSessionOptions { KernelIdNamespace = "b" });
        var kernelA = await a.InstallAsync(FireDamagePluginPackage.Create());
        var kernelB = await b.InstallAsync(FireDamagePluginPackage.Create());

        Assert.True(a.TryGetOwned(FireDamage, out var ownedA));
        Assert.Same(kernelA, ownedA);
        Assert.False(a.TryGetOwned(kernelB.InstallId, out _));
        await a.UpdateSettingsAsync(FireDamage, new Dictionary<string, object?> { ["DamageType"] = "ice" });
        Assert.Equal("ice", kernelA.Value.Get<string>("DamageType"));
        Assert.NotEqual("ice", kernelB.Value.Get<string>("DamageType"));

        Assert.True(b.Uninstall(FireDamage));
        Assert.True(kernelB.IsRevoked);
        Assert.False(kernelA.IsRevoked);
        Assert.False(b.Uninstall(FireDamage));
        Assert.Same(kernelA, server.Kernels.Get(FireDamage));

        b.Dispose();
        Assert.False(kernelA.IsRevoked);
        a.Dispose();
        Assert.True(kernelA.IsRevoked);
        Assert.Empty(server.Kernels.Snapshot());
    }

    [Fact]
    public async Task Within_one_namespace_an_id_another_session_holds_is_still_refused()
    {
        using var server = PluginAddendumTestPolicies.CreateServer();
        using var first = server.CreateSession(new PluginSessionOptions { KernelIdNamespace = "shared" });
        using var second = server.CreateSession(new PluginSessionOptions { KernelIdNamespace = "shared" });
        var kernel = await first.InstallAsync(FireDamagePluginPackage.Create());

        var error = await Assert.ThrowsAsync<SandboxValidationException>(
            () => second.InstallAsync(FireDamagePluginPackage.Create()).AsTask());

        Assert.Contains(error.Diagnostics, d => d.Code == "DBXK060");
        Assert.False(kernel.IsRevoked);
    }

    [Fact]
    public async Task Same_session_reinstall_replaces_its_own_kernel_only()
    {
        using var server = PluginAddendumTestPolicies.CreateServer();
        var direct = await server.InstallAsync(FireDamagePluginPackage.Create());
        using var session = server.CreateSession(new PluginSessionOptions { KernelIdNamespace = "p" });
        var first = await session.InstallAsync(FireDamagePluginPackage.Create());
        var second = await session.InstallAsync(FireDamagePluginPackage.Create());

        Assert.True(first.IsRevoked);
        Assert.False(second.IsRevoked);
        Assert.False(direct.IsRevoked);
        Assert.Null(direct.KernelIdNamespace);
        // The shared namespace's current kernel wins a lookup that names no namespace.
        Assert.Same(direct, server.Kernels.Get(FireDamage));
        Assert.Same(second, server.Kernels.Get("p", FireDamage));
        Assert.Equal(2, server.Kernels.Snapshot().Count);
    }

    [Fact]
    public async Task A_namespaced_server_extension_leaves_the_hosts_registration_alone()
    {
        using var server = DotBoxD.Plugins.PluginServer.Create(
            configureHost: RpcKernelTestPackages.AddKillBinding,
            defaultPolicy: RpcKernelTestPackages.KillPolicy());
        await server.RegisterServerExtensionAsync<IMonsterKillerService, BatchKillerKernel>();
        var proxy = server.ServerExtension<IMonsterKillerService>();
        using var session = server.CreateSession(new PluginSessionOptions { KernelIdNamespace = "p" });

        var kernel = await session.InstallServerExtensionAsync(KernelPackageRegistry.Resolve(typeof(BatchKillerKernel)));
        Assert.True(session.Uninstall(kernel.Manifest.PluginId));

        Assert.Same(proxy, server.ServerExtension<IMonsterKillerService>());
        Assert.Equal([new KillResult(1, false), new KillResult(2, true)], proxy.KillMonsters([1, 2]));
    }

    [Theory]
    [InlineData("")]
    [InlineData("a\nb")]
    public void Options_refuse_an_empty_or_control_character_namespace(string value)
        => Assert.Throws<ArgumentException>(() => new PluginSessionOptions { KernelIdNamespace = value });

    [Fact]
    public void Options_refuse_an_overlong_namespace()
        => Assert.Throws<ArgumentException>(
            () => new PluginSessionOptions { KernelIdNamespace = new string('n', PluginSessionOptions.MaxKernelIdNamespaceLength + 1) });
}
