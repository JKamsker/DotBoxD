using DotBoxD.Kernels.Model;

namespace DotBoxD.Plugins;

/// <summary>
/// Applies <see cref="PluginSessionOptions"/> to one session's installs. Not thread-safe: the owning session calls it
/// only while it holds its install gate.
/// </summary>
internal sealed class PluginSessionInstallLimiter(PluginSessionOptions options)
{
    private int _attempts;

    /// <summary>
    /// Admits or refuses one install before anything is validated or compiled. <paramref name="ownedKernels"/> is the
    /// session's current (pruned) kernel count; <paramref name="isReplacement"/> reports whether the package replaces
    /// a plugin id the session owns and is consulted only at the limit.
    /// </summary>
    public void Admit(int ownedKernels, Func<bool> isReplacement, bool staged)
    {
        if (options.MaxInstallAttempts is { } maxAttempts)
        {
            if (_attempts >= maxAttempts)
            {
                throw Refused(
                    "DBXK069",
                    $"this session has used all {maxAttempts} install attempts it is allowed.");
            }

            _attempts++;
        }

        if (options.MaxOwnedKernels is not { } maxKernels || ownedKernels < maxKernels)
        {
            return;
        }

        // A direct replacement retires the incumbent as it registers, so the count does not grow. A staged one holds
        // both until promotion, so allow it only while the session is not already one over the limit.
        if (isReplacement() && (!staged || ownedKernels <= maxKernels))
        {
            return;
        }

        throw Refused(
            "DBXK068",
            $"this session already owns {ownedKernels} kernels and may own at most {maxKernels}.");
    }

    private static SandboxValidationException Refused(string code, string message)
        => new([new SandboxDiagnostic(code, message)]);
}
