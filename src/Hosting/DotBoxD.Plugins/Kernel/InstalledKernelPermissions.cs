using DotBoxD.Capabilities;

namespace DotBoxD.Plugins.Kernel;

internal static class InstalledKernelPermissions
{
    internal static bool CanExecute(
        CapabilityPolicy policy, CapabilitySession session, PluginManifest manifest, string? callbackEvent = null)
    {
        var now = DateTimeOffset.UtcNow;
        bool Allows(string id, string resource, string action) =>
            CapabilityAuthorizer.Authorize(policy, session, id, resource, action, now).Allowed;

        if (!Allows("kernel.execute", manifest.PluginId, "execute"))
        {
            return false;
        }
        var callbackDeclared = callbackEvent is null;
        foreach (var subscription in manifest.Subscriptions)
        {
            if (!Allows("event.subscribe", subscription.Event, "subscribe"))
            {
                return false;
            }
            if (!subscription.LocalTerminal && !subscription.ResultLocalTerminal)
            {
                continue;
            }
            if (!Allows("event.project", subscription.Event, "project") ||
                !Allows("event.callback", subscription.Event, "callback"))
            {
                return false;
            }
            callbackDeclared |= string.Equals(subscription.Event, callbackEvent, StringComparison.Ordinal);
        }
        return callbackDeclared;
    }
}
