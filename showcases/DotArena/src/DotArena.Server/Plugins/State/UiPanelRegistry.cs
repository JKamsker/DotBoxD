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
    public static readonly UiPolicy Policy = new() { MaxPackageBytes = 128 * 1024, MaxNodes = 64 };

    private readonly object _gate = new();
    private readonly Dictionary<string, UiPanel> _panels = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _json = new(StringComparer.Ordinal);
    private long _generation;

    public bool Offer(string owner, string perkId, string packageJson, out string? error)
    {
        error = null;
        if (!catalog.IsOwnedBy(perkId, owner))
        {
            error = $"perk '{perkId}' is not owned by '{owner}'";
            return false;
        }

        lock (_gate)
        {
            // Re-offering the identical package keeps the generation, so viewers do not reinstall it.
            if (_panels.TryGetValue(perkId, out var current) && current.Owner == owner &&
                string.Equals(_json.GetValueOrDefault(perkId), packageJson, StringComparison.Ordinal))
            {
                return true;
            }
        }

        UiPackage package;
        try
        {
            package = UiPackageJson.Import(packageJson, Policy);
        }
        catch (Exception ex) when (ex is UiValidationException or ArgumentException or FormatException
            or System.Text.Json.JsonException or InvalidOperationException)
        {
            error = ex.Message;
            return false;
        }

        lock (_gate)
        {
            _panels[perkId] = new UiPanel(owner, perkId, package, ++_generation);
            _json[perkId] = packageJson;
        }

        return true;
    }

    public UiPanel? Find(string perkId)
    {
        lock (_gate)
        {
            return _panels.GetValueOrDefault(perkId);
        }
    }

    public void RemoveOwner(string owner)
    {
        lock (_gate)
        {
            foreach (var perk in _panels.Where(p => p.Value.Owner == owner).Select(p => p.Key).ToArray())
            {
                _panels.Remove(perk);
                _json.Remove(perk);
            }
        }
    }
}
