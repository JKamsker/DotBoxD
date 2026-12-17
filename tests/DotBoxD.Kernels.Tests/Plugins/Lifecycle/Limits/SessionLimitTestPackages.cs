using System.Reflection;
using DotBoxD.Kernels.Model;
using DotBoxD.Kernels.Tests._TestSupport;
using DotBoxD.Plugins;

namespace DotBoxD.Kernels.Tests.Plugins.Lifecycle.Limits;

internal static class SessionLimitTestPackages
{
    public static PluginServer CreateServer(PluginSessionOptions? sessionOptions = null)
        => PluginServer.Create(defaultPolicy: PluginAddendumTestPolicies.LongWall(), sessionOptions: sessionOptions);

    public static PluginPackage Event(string pluginId)
    {
        var package = FireDamagePluginPackage.Create();
        var metadata = new Dictionary<string, string>(package.Module.Metadata, StringComparer.Ordinal)
        {
            ["pluginId"] = pluginId,
        };
        return package with
        {
            Manifest = package.Manifest with { PluginId = pluginId },
            Module = package.Module with { Id = pluginId, Metadata = metadata },
        };
    }

    // Fails package validation (DBXK011) if it ever reaches it, so a limit refusal proves the limit ran first.
    public static PluginPackage Malformed()
    {
        var package = FireDamagePluginPackage.Create();
        return package with { Manifest = package.Manifest with { PluginId = "not-the-module-id" } };
    }

    public static async Task<string> RefusalCode(Func<ValueTask<DotBoxD.Plugins.Kernel.InstalledKernel>> install)
    {
        var ex = await Assert.ThrowsAsync<SandboxValidationException>(async () => await install());
        return ex.Diagnostics[0].Code;
    }

    public static string[] OwnedInstallIds(PluginSession session)
        => [.. (HashSet<string>)typeof(PluginSession)
            .GetField("_ownedInstallIds", BindingFlags.Instance | BindingFlags.NonPublic)!
            .GetValue(session)!];
}
