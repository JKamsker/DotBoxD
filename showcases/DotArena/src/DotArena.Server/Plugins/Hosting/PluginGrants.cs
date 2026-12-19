namespace DotArena.Server.Plugins.Hosting;

/// <summary>
/// What one plugin identity may do. A plugin gets capabilities, never a privilege level: the operator config
/// lists exactly which world capabilities each plugin's sandboxed code may be granted, and the same list gates
/// that plugin's direct RPC calls. <see cref="ArenaCapabilities.ExactPower"/> is never accepted here.
/// </summary>
public sealed class PluginGrants
{
    private readonly HashSet<string> _capabilities;

    public PluginGrants(string pluginName, IEnumerable<string> capabilities)
    {
        PluginName = pluginName;
        _capabilities = new HashSet<string>(
            capabilities.Where(c => !string.Equals(c, ArenaCapabilities.ExactPower, StringComparison.Ordinal)),
            StringComparer.Ordinal);
    }

    public string PluginName { get; }

    public IReadOnlyCollection<string> Capabilities => _capabilities;

    public bool Allows(string capability) => _capabilities.Contains(capability);
}

/// <summary>
/// The plugin on whose behalf host bindings are currently executing. Set by the per-connection control service
/// around a server-extension invocation, so host bindings shared by every sandboxed kernel can still apply
/// per-plugin ownership checks (for example "this bot belongs to the caller").
/// </summary>
public static class CallerContext
{
    private static readonly AsyncLocal<PluginGrants?> s_current = new();

    public static PluginGrants? Current => s_current.Value;

    public static Scope Enter(PluginGrants grants) => new(grants);

    public readonly struct Scope : IDisposable
    {
        private readonly PluginGrants? _previous;

        internal Scope(PluginGrants grants)
        {
            _previous = s_current.Value;
            s_current.Value = grants;
        }

        public void Dispose() => s_current.Value = _previous;
    }
}
