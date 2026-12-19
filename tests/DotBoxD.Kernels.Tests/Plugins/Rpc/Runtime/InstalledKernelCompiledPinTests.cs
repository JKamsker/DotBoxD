using DotBoxD.Kernels.Sandbox;
using DotBoxD.Kernels.Sandbox.Values;
using DotBoxD.Plugins;
using DotBoxD.Plugins.Kernel;

namespace DotBoxD.Kernels.Tests.Plugins.Rpc;

/// <summary>
/// Regression: the host's compiled caches are shared, bounded LRUs (capacity 64). Kernels that call host
/// bindings look their executable up on every run, so more than 64 hot entrypoints across all installed
/// kernels used to evict each other and recompile (emit, verify, load a collectible context) on every run,
/// charged to whichever kernel missed. Installed kernels now pin their executables for their lifetime.
/// </summary>
public sealed class InstalledKernelCompiledPinTests
{
    private const int KernelCount = 72;
    private const int Rounds = 3;

    [Fact]
    public async Task More_binding_kernels_than_the_cache_capacity_compile_once_at_install_and_never_again()
    {
        using var server = PluginServer.Create(
            configureHost: RpcKernelTestPackages.AddKillBinding,
            defaultPolicy: RpcKernelTestPackages.KillPolicy(),
            executionMode: ExecutionMode.Compiled);
        var kernels = new InstalledKernel[KernelCount];
        for (var i = 0; i < kernels.Length; i++)
        {
            kernels[i] = await server.InstallServerExtensionAsync(Killer(i));
        }

        // Compiled-mode installs compile eagerly, so the cost is paid once per kernel by the installer.
        var afterInstall = kernels[0].HostCompiledMaterializationCount;
        Assert.Equal(KernelCount, afterInstall);

        var ids = SandboxValue.FromList([SandboxValue.FromInt32(2)], SandboxType.I32);
        for (var round = 0; round < Rounds; round++)
        {
            foreach (var kernel in kernels)
            {
                var result = Assert.IsType<ListValue>(await kernel.InvokeServerExtensionAsync([ids]));
                Assert.Single(result.Values);
                Assert.Equal(ExecutionMode.Compiled, kernel.LastExecution!.ActualMode);
            }
        }

        Assert.Equal(afterInstall, kernels[0].HostCompiledMaterializationCount);

        // Uninstall releases the pin (and its load contexts); other kernels keep theirs.
        Assert.True(server.Uninstall(kernels[0].Manifest.PluginId));
        Assert.False(kernels[0].HoldsCompiledPin);
        Assert.False(kernels[0].IsCompiledPlanPinned);
        Assert.True(kernels[1].IsCompiledPlanPinned);
        _ = await kernels[1].InvokeServerExtensionAsync([ids]);
        Assert.Equal(afterInstall, kernels[1].HostCompiledMaterializationCount);
    }

    [Fact]
    public async Task Auto_mode_binding_kernels_compile_at_most_once_each_beyond_the_cache_capacity()
    {
        using var server = PluginServer.Create(
            configureHost: RpcKernelTestPackages.AddKillBinding,
            defaultPolicy: RpcKernelTestPackages.KillPolicy());
        var kernels = new InstalledKernel[KernelCount];
        for (var i = 0; i < kernels.Length; i++)
        {
            kernels[i] = await server.InstallServerExtensionAsync(Killer(i));
        }

        // Auto mode also compiles at install, so the run that crosses the hotness threshold never compiles.
        Assert.Equal(KernelCount, kernels[0].HostCompiledMaterializationCount);

        var ids = SandboxValue.FromList([SandboxValue.FromInt32(1)], SandboxType.I32);
        var autoRounds = new SandboxExecutionOptions().AutoCompileThreshold + Rounds;
        for (var round = 0; round < autoRounds; round++)
        {
            foreach (var kernel in kernels)
            {
                _ = await kernel.InvokeServerExtensionAsync([ids]);
            }
        }

        Assert.Equal(KernelCount, kernels[0].HostCompiledMaterializationCount);
        Assert.All(kernels, kernel => Assert.Equal(ExecutionMode.Compiled, kernel.LastExecution!.ActualMode));
    }

    [Fact]
    public async Task The_host_execution_mode_wins_over_the_manifest_declared_mode()
    {
        using var server = PluginServer.Create(
            configureHost: RpcKernelTestPackages.AddKillBinding,
            defaultPolicy: RpcKernelTestPackages.KillPolicy(),
            executionMode: ExecutionMode.Interpreted);
        var package = Killer(0);
        package = package with { Manifest = package.Manifest with { Mode = ExecutionMode.Compiled } };
        var kernel = await server.InstallServerExtensionAsync(package);

        _ = await kernel.InvokeServerExtensionAsync([SandboxValue.FromList([], SandboxType.I32)]);

        Assert.Equal(ExecutionMode.Interpreted, kernel.LastExecution!.ActualMode);
        Assert.False(kernel.IsCompiledPlanPinned);
        Assert.Equal(0, kernel.HostCompiledMaterializationCount);
    }

    [Fact]
    public async Task Revoking_a_kernel_releases_its_compiled_pin()
    {
        using var server = PluginServer.Create(
            configureHost: RpcKernelTestPackages.AddKillBinding,
            defaultPolicy: RpcKernelTestPackages.KillPolicy(),
            executionMode: ExecutionMode.Compiled);
        var kernel = await server.InstallServerExtensionAsync(Killer(0));
        Assert.True(kernel.IsCompiledPlanPinned);

        kernel.Revoke();

        Assert.False(kernel.HoldsCompiledPin);
        Assert.False(kernel.IsCompiledPlanPinned);
    }

    private static PluginPackage Killer(int index)
    {
        var template = RpcKernelTestPackages.MonsterKiller();
        var id = "monster-killer-" + index.ToString("D3", System.Globalization.CultureInfo.InvariantCulture);
        var metadata = new Dictionary<string, string>(template.Module.Metadata) { ["pluginId"] = id };
        return template with
        {
            Manifest = template.Manifest with { PluginId = id },
            Module = template.Module with { Id = id, Metadata = metadata }
        };
    }
}
