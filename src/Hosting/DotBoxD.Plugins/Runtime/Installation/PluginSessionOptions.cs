namespace DotBoxD.Plugins;

/// <summary>
/// Install limits for one <see cref="PluginSession"/>. Pass it to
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
    private readonly int? _maxOwnedKernels;
    private readonly int? _maxInstallAttempts;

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

    internal bool HasLimits => _maxOwnedKernels is not null || _maxInstallAttempts is not null;

    private static int? RequireNonNegative(int? value, string paramName)
    {
        if (value is < 0)
        {
            throw new ArgumentOutOfRangeException(paramName, value, "The limit must be zero or greater, or null for no limit.");
        }

        return value;
    }
}
