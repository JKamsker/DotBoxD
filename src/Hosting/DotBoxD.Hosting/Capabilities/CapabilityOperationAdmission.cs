namespace DotBoxD.Hosting.Capabilities;

/// <summary>
/// Per-plugin concurrency admission shared by brokered operations. <c>CapabilityBroker</c> passes one
/// instance to its HTTP and storage brokers so <c>CapabilityResourceLimits.MaxConcurrentOperations</c>
/// bounds all in-flight operations of a plugin together. A host composing its own brokers can share
/// an instance the same way, or give each broker its own to bound them separately.
/// </summary>
public sealed class CapabilityOperationAdmission
{
    private readonly Dictionary<string, int> _active = new(StringComparer.Ordinal);
    private readonly object _gate = new();

    /// <summary>Admits one operation unless the plugin already has the maximum number in flight.</summary>
    public bool TryEnter(string pluginId, int maxConcurrentOperations)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxConcurrentOperations, 1);
        lock (_gate)
        {
            var active = _active.GetValueOrDefault(pluginId);
            if (active >= maxConcurrentOperations)
            {
                return false;
            }

            _active[pluginId] = active + 1;
            return true;
        }
    }

    /// <summary>Releases one operation admitted by <see cref="TryEnter"/>.</summary>
    public void Exit(string pluginId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        lock (_gate)
        {
            var active = _active.GetValueOrDefault(pluginId);
            if (active <= 1)
            {
                _active.Remove(pluginId);
            }
            else
            {
                _active[pluginId] = active - 1;
            }
        }
    }

    /// <summary>Returns the number of admitted, unfinished operations for a plugin.</summary>
    public int GetActiveOperations(string pluginId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        lock (_gate)
        {
            return _active.GetValueOrDefault(pluginId);
        }
    }
}
