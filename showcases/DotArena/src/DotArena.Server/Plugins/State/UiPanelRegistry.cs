using DotBoxD.UI;

namespace DotArena.Server.Plugins.State;

/// <summary>A validated plugin UI package and the perk it belongs to. <see cref="Generation"/> is unique per offer.</summary>
public sealed record UiPanel(string Owner, string PerkId, UiPackage Package, long Generation);

/// <summary>
/// Plugin-contributed UI panels. A panel is imported through the full <see cref="UiPackageJson"/> boundary (size,
/// depth, schema, kernel IR) before it is stored, and it is dropped the moment its plugin disconnects; viewers
/// notice the generation change and dispose their sessions.
/// </summary>
public sealed class UiPanelRegistry(PerkCatalog catalog)
{
    /// <summary>
    /// What a panel may contain. Every viewer installs the package and runs its kernels on each refresh, so the
    /// limits are sized to a small heads-up panel, not to the framework's defaults: a handful of kernels, short
    /// text, and only primitives that display. Text boxes, check boxes and sliders are left out so a panel cannot
    /// pose as a host form and ask the viewer to type something into it.
    /// </summary>
    public static readonly UiPolicy Policy = new()
    {
        AllowedPrimitives =
        [
            UiPrimitive.Stack, UiPrimitive.Grid, UiPrimitive.Border, UiPrimitive.Text, UiPrimitive.Button, UiPrimitive.ProgressBar
        ],
        MaxPackageBytes = 32 * 1024,
        MaxNodes = 64,
        MaxChildren = 32,
        MaxItems = 32,
        MaxKernels = 8,
        MaxKernelBytes = 16 * 1024,
        MaxEvents = 16,
        MaxStateSlots = 16,
        MaxStateBytes = 16 * 1024,
        MaxStringLength = 512,
        MaxResources = 0,
        // Every click runs the panel's kernels on the host; a person clicks a few times a second.
        MaxInputEventsPerSecond = 10
    };

    /// <summary>
    /// How often a plugin may replace a perk's panel with a different one. Every viewer reinstalls the package when
    /// it changes, so a plugin alternating two packages would otherwise make all of them do that once a second.
    /// </summary>
    public static readonly TimeSpan MinChangeInterval = TimeSpan.FromSeconds(10);

    private readonly object _gate = new();
    private readonly Dictionary<string, (UiPanel Panel, string Json, long ChangedAt)> _panels = new(StringComparer.Ordinal);
    private long _generation;

    /// <summary>Re-offering the identical package keeps the generation, so viewers do not reinstall it.</summary>
    public bool IsCurrent(string owner, string perkId, string packageJson)
    {
        lock (_gate)
        {
            return _panels.TryGetValue(perkId, out var current) && current.Panel.Owner == owner &&
                string.Equals(current.Json, packageJson, StringComparison.Ordinal);
        }
    }

    /// <summary>Checks ownership and imports the package; nothing is stored yet.</summary>
    public UiPackage? Import(string owner, string perkId, string packageJson, out string? error)
    {
        error = null;
        if (!catalog.IsOwnedBy(perkId, owner))
        {
            error = "the perk is not owned by '" + owner + "'";
            return null;
        }

        try
        {
            return UiPackageJson.Import(packageJson, Policy);
        }
        catch (Exception ex) when (ex is UiValidationException or ArgumentException or FormatException
            or System.Text.Json.JsonException or InvalidOperationException or DotBoxD.Kernels.Model.SandboxValidationException)
        {
            error = ex.Message;
            return null;
        }
    }

    /// <summary>Makes an imported package the perk's panel.</summary>
    public bool Store(string owner, string perkId, string packageJson, UiPackage package, out string? error)
    {
        error = null;
        lock (_gate)
        {
            if (!catalog.IsOwnedBy(perkId, owner))
            {
                error = "the perk is not owned by '" + owner + "'";
                return false;
            }

            var now = Environment.TickCount64;
            if (_panels.TryGetValue(perkId, out var current) && now - current.ChangedAt < (long)MinChangeInterval.TotalMilliseconds)
            {
                error = $"the panel was replaced less than {MinChangeInterval.TotalSeconds:0} s ago";
                return false;
            }

            _panels[perkId] = (new UiPanel(owner, perkId, package, ++_generation), packageJson, now);
            return true;
        }
    }

    /// <summary>Imports and stores in one step (no trial install); see the registry service for the full offer path.</summary>
    public bool Offer(string owner, string perkId, string packageJson, out string? error)
    {
        if (IsCurrent(owner, perkId, packageJson))
        {
            error = null;
            return true;
        }

        return Import(owner, perkId, packageJson, out error) is { } package && Store(owner, perkId, packageJson, package, out error);
    }

    public UiPanel? Find(string perkId)
    {
        lock (_gate)
        {
            return _panels.TryGetValue(perkId, out var entry) ? entry.Panel : null;
        }
    }

    public void RemoveOwner(string owner)
    {
        lock (_gate)
        {
            foreach (var perk in _panels.Where(p => p.Value.Panel.Owner == owner).Select(p => p.Key).ToArray())
            {
                _panels.Remove(perk);
            }
        }
    }
}
