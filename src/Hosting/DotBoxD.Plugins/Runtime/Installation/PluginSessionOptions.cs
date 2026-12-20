namespace DotBoxD.Plugins;

/// <summary>
/// Install limits and the kernel id namespace for one <see cref="PluginSession"/>. Pass it to
/// <see cref="PluginServer.CreateSession(PluginSessionOptions)"/> for one session, or as the <c>sessionOptions</c>
/// argument of <c>PluginServer.Create</c> to make it the default for every session the server creates without
/// explicit options, including sessions minted by helpers such as <c>PluginConnectionHost</c>. Every limit is
/// <see langword="null"/> (unlimited) by default.
/// </summary>
/// <remarks>
/// A session that serves an untrusted connection should set both limits: each install compiles a kernel, and the
/// plugin chooses the ids. A refused install throws <see cref="DotBoxD.Kernels.Model.SandboxValidationException"/>
/// (<c>DBXK068</c> or <c>DBXK069</c>) before the package is validated or compiled.
/// </remarks>
public sealed class PluginSessionOptions
{
    /// <summary>The longest <see cref="KernelIdNamespace"/> accepted.</summary>
    public const int MaxKernelIdNamespaceLength = 256;

    private readonly int? _maxOwnedKernels;
    private readonly int? _maxInstallAttempts;
    private readonly string? _kernelIdNamespace;

    /// <summary>
    /// Most kernels the session may own at once, or <see langword="null"/> for no limit. An install that would add a
    /// kernel past the limit is refused with <c>DBXK068</c>. Replacing a plugin id the session already owns is not a
    /// new kernel and is allowed at the limit; a staged replacement (<see cref="PluginSession.InstallStagedAsync"/>)
    /// may hold one kernel over the limit until it is promoted or rolled back. Uninstalling, or the host removing an
    /// owned kernel, frees its slot. Zero refuses every install.
    /// </summary>
    public int? MaxOwnedKernels
    {
        get => _maxOwnedKernels;
        init => _maxOwnedKernels = RequireNonNegative(value, nameof(MaxOwnedKernels));
    }

    /// <summary>
    /// Most installs the session will start over its lifetime, or <see langword="null"/> for no limit. An install
    /// counts once it holds the session's install gate and would otherwise go on to validate and compile the package,
    /// whatever happens next: it succeeds, fails validation or compilation, is cancelled, is rolled back, or is refused
    /// by <see cref="MaxOwnedKernels"/>. Replacements count too, and uninstalling refunds nothing. Once spent,
    /// installs are refused with <c>DBXK069</c>. Calls that stop earlier compile nothing and do not count: a disposed
    /// session, a cancelled wait for the gate, a failing <c>validate</c> or <c>policy</c> callback of
    /// <see cref="PluginSession.InstallAndWireAsync"/>, or a local-terminal retry it answers with the kernel the
    /// session already owns. Zero refuses every install.
    /// </summary>
    public int? MaxInstallAttempts
    {
        get => _maxInstallAttempts;
        init => _maxInstallAttempts = RequireNonNegative(value, nameof(MaxInstallAttempts));
    }

    /// <summary>
    /// The kernel id namespace of the session, or <see langword="null"/> (the default) for the namespace shared with
    /// kernels installed directly on the server and with every session that has none. A plugin id names one kernel
    /// per namespace: a session can neither see, replace nor block a kernel in another namespace, and its own lookups
    /// (<see cref="PluginSession.TryGetOwned"/>, <see cref="PluginSession.UpdateSettingsAsync"/>,
    /// <see cref="PluginSession.Uninstall"/>) resolve ids within it. Give each plugin identity its own namespace, chosen
    /// by the host (for example the plugin's configured name), so a plugin cannot take the ids of a plugin that has not
    /// installed yet. Host code reaches a namespaced kernel with <see cref="KernelRegistry.TryGet(string?, string, out DotBoxD.Plugins.Kernel.InstalledKernel)"/>.
    /// Setting it on the server's default options puts every session in one namespace, which isolates nothing.
    /// </summary>
    public string? KernelIdNamespace
    {
        get => _kernelIdNamespace;
        init => _kernelIdNamespace = RequireNamespace(value);
    }

    internal bool HasLimits => _maxOwnedKernels is not null || _maxInstallAttempts is not null;

    private static string? RequireNamespace(string? value)
    {
        if (value is not null && (value.Length is 0 or > MaxKernelIdNamespaceLength || value.Any(char.IsControl)))
        {
            throw new ArgumentException(
                $"A kernel id namespace must be 1 to {MaxKernelIdNamespaceLength} characters without control characters, or null.",
                nameof(KernelIdNamespace));
        }

        return value;
    }

    private static int? RequireNonNegative(int? value, string paramName)
    {
        if (value is < 0)
        {
            throw new ArgumentOutOfRangeException(paramName, value, "The limit must be zero or greater, or null for no limit.");
        }

        return value;
    }
}
