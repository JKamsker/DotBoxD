namespace DotBoxD.Plugins;

public sealed partial class PluginServer
{
    private readonly object _lifecycleGate = new();

    /// <summary>
    /// Creates a new ownership session. Every kernel installed through the session is tagged with it
    /// as the owner, so no other session can replace or mutate it; disposing the session revokes and
    /// unregisters the kernels it owns. Use one session per untrusted connection. The session uses the
    /// server's default <see cref="PluginSessionOptions"/> (the <c>sessionOptions</c> passed to
    /// <c>Create</c>), if any.
    /// </summary>
    public PluginSession CreateSession()
    {
        ThrowIfDisposed();
        return new PluginSession(this, capabilitySession: null, _defaultSessionOptions);
    }

    /// <summary>
    /// Creates an ownership session with explicit install limits, replacing the server's default
    /// <see cref="PluginSessionOptions"/> for this session. See <see cref="CreateSession()"/>.
    /// </summary>
    public PluginSession CreateSession(PluginSessionOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        ThrowIfDisposed();
        return new PluginSession(this, capabilitySession: null, options);
    }

    /// <summary>
    /// Creates an ownership session bound to a host-owned <paramref name="capabilitySession"/>, typically
    /// the session of the authenticated connection or worker. Installs through it are rejected unless the
    /// manifest plugin id equals the bound identity, and a shared capability policy must belong to the same
    /// identity and policy snapshot. Installed kernels authorize with this session, so revoking it stops them.
    /// Installs with a shared capability policy are accepted only through a bound session. The session uses
    /// the server's default <see cref="PluginSessionOptions"/>, if any.
    /// </summary>
    public PluginSession CreateSession(DotBoxD.Capabilities.CapabilitySession capabilitySession)
    {
        ArgumentNullException.ThrowIfNull(capabilitySession);
        ThrowIfDisposed();
        return new PluginSession(this, capabilitySession, _defaultSessionOptions);
    }

    /// <summary>
    /// Creates a session bound to <paramref name="capabilitySession"/> (see
    /// <see cref="CreateSession(DotBoxD.Capabilities.CapabilitySession)"/>) with explicit install limits that replace
    /// the server's default <see cref="PluginSessionOptions"/> for this session.
    /// </summary>
    public PluginSession CreateSession(
        DotBoxD.Capabilities.CapabilitySession capabilitySession,
        PluginSessionOptions options)
    {
        ArgumentNullException.ThrowIfNull(capabilitySession);
        ArgumentNullException.ThrowIfNull(options);
        ThrowIfDisposed();
        return new PluginSession(this, capabilitySession, options);
    }

    private bool TryBeginDispose()
    {
        lock (_lifecycleGate)
        {
            return Interlocked.Exchange(ref _disposed, 1) == 0;
        }
    }
}
