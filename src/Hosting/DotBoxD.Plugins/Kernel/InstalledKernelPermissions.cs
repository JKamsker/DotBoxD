using DotBoxD.Capabilities;
using DotBoxD.Plugins.Runtime;

namespace DotBoxD.Plugins.Kernel;

internal static class InstalledKernelPermissions
{
    /// <summary>Action a target kernel's policy grants to another plugin id on <c>kernel.invoke</c>.</summary>
    internal const string InvokeAction = "invoke";

    /// <summary>
    /// The shared grants an install checks before any module capability: <c>kernel.install</c> plus everything
    /// <see cref="CanExecute"/> checks for this manifest.
    /// </summary>
    internal static IEnumerable<(string Id, string Resource, string Action)> InstallPermissions(PluginManifest manifest)
    {
        yield return ("kernel.install", manifest.PluginId, "install");
        yield return ("kernel.execute", manifest.PluginId, "execute");
        foreach (var subscription in manifest.Subscriptions.OfType<HookSubscriptionManifest>())
        {
            yield return ("event.subscribe", subscription.Event, "subscribe");
            if (subscription.LocalTerminal || subscription.ResultLocalTerminal)
            {
                yield return ("event.project", subscription.Event, "project");
                yield return ("event.callback", subscription.Event, "callback");
            }
        }
    }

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

    /// <summary>
    /// Checks delivery of <paramref name="eventName"/> to an event kernel, however it was attached: the
    /// manifest must declare a matching subscription (whose <c>event.subscribe</c> grant
    /// <see cref="CanExecute"/> checks), or, for a manifest without subscriptions, the policy must grant
    /// <c>event.subscribe</c> on the delivered event itself.
    /// </summary>
    internal static bool CanDeliver(
        CapabilityPolicy policy, CapabilitySession session, PluginManifest manifest, string eventName)
    {
        // Callers check CanExecute first, which covers each declared subscription's grant.
        if (manifest.Subscriptions.Count != 0)
        {
            return manifest.Subscriptions.Any(subscription => EventNameMatch.Matches(subscription.Event, eventName));
        }

        return CapabilityAuthorizer.Authorize(
            policy, session, "event.subscribe", eventName, "subscribe", DateTimeOffset.UtcNow).Allowed;
    }

    /// <summary>
    /// Authorizes a server-extension caller: the installing plugin itself (same identity and policy
    /// version), or a plugin id the installer's policy grants <c>kernel.invoke</c> with action
    /// <c>invoke</c>.
    /// </summary>
    internal static bool CanInvoke(CapabilityPolicy policy, CapabilitySession installer, CapabilitySession caller)
    {
        if (caller.RevocationToken.IsCancellationRequested || !CapabilityAuthorizer.IsCurrent(policy, installer))
        {
            return false;
        }

        return Equals(caller.Identity, installer.Identity) && caller.PolicyVersion == installer.PolicyVersion ||
            CapabilityAuthorizer.Authorize(
                policy, installer, "kernel.invoke", caller.Identity.Id, InvokeAction, DateTimeOffset.UtcNow).Allowed;
    }
}
