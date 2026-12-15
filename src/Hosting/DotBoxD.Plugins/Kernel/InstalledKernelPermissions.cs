using DotBoxD.Capabilities;

namespace DotBoxD.Plugins.Kernel;

internal static class InstalledKernelPermissions
{
    internal static bool CanExecute(CapabilityPolicy policy, CapabilitySession session, PluginManifest manifest)
    {
        var now = DateTimeOffset.UtcNow;
        bool Allows(string id, string resource, string action) =>
            CapabilityAuthorizer.Authorize(policy, session, id, resource, action, now).Allowed;

        if (!Allows("kernel.execute", manifest.PluginId, "execute"))
        {
            return false;
        }
        foreach (var subscription in manifest.Subscriptions)
        {
            if (!Allows("event.subscribe", subscription.Event, "subscribe"))
            {
                return false;
            }
            if ((subscription.LocalTerminal || subscription.ResultLocalTerminal) &&
                (!Allows("event.project", subscription.Event, "project") ||
                 !Allows("event.callback", subscription.Event, "callback")))
            {
                return false;
            }
        }
        return true;
    }
}
