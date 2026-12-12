namespace DotBoxD.Plugins.Runtime;

internal static class RemoteInstallResult
{
    internal static void RequireSubscriptionId(
        Func<PluginPackage, ValueTask<string>> install,
        PluginPackage package)
    {
        if (Task.Run(() => install(package).AsTask()).GetAwaiter().GetResult() is null)
        {
            throw new InvalidOperationException("Remote installation returned a null subscription id.");
        }
    }
}
