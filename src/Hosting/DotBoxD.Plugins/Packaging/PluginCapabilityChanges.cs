namespace DotBoxD.Plugins.Packaging;

/// <summary>What one kind of permission gained, lost and kept, each sorted and without duplicates.</summary>
public sealed class PluginPermissionDelta
{
    internal PluginPermissionDelta(IEnumerable<string> previous, IEnumerable<string> next)
    {
        var before = previous.ToHashSet(StringComparer.Ordinal);
        var after = next.ToHashSet(StringComparer.Ordinal);
        Added = Sorted(after.Except(before, StringComparer.Ordinal));
        Removed = Sorted(before.Except(after, StringComparer.Ordinal));
        Unchanged = Sorted(before.Intersect(after, StringComparer.Ordinal));
    }

    public IReadOnlyList<string> Added { get; }

    public IReadOnlyList<string> Removed { get; }

    public IReadOnlyList<string> Unchanged { get; }

    private static IReadOnlyList<string> Sorted(IEnumerable<string> values)
        => Array.AsReadOnly(values.Order(StringComparer.Ordinal).ToArray());
}

/// <summary>
/// What a plugin upgrade asks for compared with the previous package, for review before installing it. It reports
/// requests, not grants: the host policy still decides, and install still checks the manifest against the IR.
/// </summary>
public sealed class PluginCapabilityChanges
{
    private PluginCapabilityChanges(PluginPackage previous, PluginPackage next)
    {
        Capabilities = Delta(previous, next, static package =>
            package.Manifest.RequiredCapabilities.Concat(package.Module.CapabilityRequests.Select(request => request.Id)));
        Effects = Delta(previous, next, static package => package.Manifest.Effects);
        Events = Delta(previous, next, static package =>
            package.Manifest.Subscriptions.Select(subscription => subscription.Event));
        CallbackEvents = Delta(previous, next, static package =>
            package.Manifest.Subscriptions
                .Where(subscription => subscription.LocalTerminal || subscription.ResultLocalTerminal)
                .Select(subscription => subscription.Event));
        ResultEvents = Delta(previous, next, static package =>
            package.Manifest.Subscriptions
                .Where(subscription => subscription.ResultType is not null)
                .Select(subscription => subscription.Event));
    }

    /// <summary>Capability IDs the package requires.</summary>
    public PluginPermissionDelta Capabilities { get; }

    /// <summary>Sandbox effects the package declares.</summary>
    public PluginPermissionDelta Effects { get; }

    /// <summary>Events the package subscribes to.</summary>
    public PluginPermissionDelta Events { get; }

    /// <summary>Subscribed events whose data or result crosses to the plugin's own process.</summary>
    public PluginPermissionDelta CallbackEvents { get; }

    /// <summary>Subscribed events the package answers with a result the host uses, instead of only observing.</summary>
    public PluginPermissionDelta ResultEvents { get; }

    /// <summary>
    /// Whether any of the lists gained an entry. Other manifest changes, such as hook priority, projected types,
    /// live settings and entrypoints, are not compared.
    /// </summary>
    public bool RequiresAdditionalPermission
        => Capabilities.Added.Count + Effects.Added.Count + Events.Added.Count +
           CallbackEvents.Added.Count + ResultEvents.Added.Count > 0;

    /// <summary>
    /// Compares two versions of the same plugin. Packages do not name a publisher, so check separately that
    /// <see cref="VerifiedPluginArtifact.Publisher"/> is the one that published the installed version.
    /// </summary>
    /// <param name="previous">The installed package, for example <see cref="Kernel.InstalledKernel.Package"/>.</param>
    /// <param name="next">The proposed package, for example <see cref="VerifiedPluginArtifact.Package"/>.</param>
    /// <exception cref="ArgumentException">The packages have different plugin IDs.</exception>
    public static PluginCapabilityChanges Compare(PluginPackage previous, PluginPackage next)
    {
        ArgumentNullException.ThrowIfNull(previous);
        ArgumentNullException.ThrowIfNull(next);
        if (!string.Equals(previous.Manifest.PluginId, next.Manifest.PluginId, StringComparison.Ordinal))
        {
            throw new ArgumentException("An upgrade must keep the plugin ID.", nameof(next));
        }

        return new PluginCapabilityChanges(previous, next);
    }

    private static PluginPermissionDelta Delta(
        PluginPackage previous,
        PluginPackage next,
        Func<PluginPackage, IEnumerable<string>> select)
        => new(select(previous), select(next));
}
