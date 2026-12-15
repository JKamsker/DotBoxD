namespace DotBoxD.Isolation;

/// <summary>
/// Windows-specific hardening for <see cref="WindowsAppContainerBackend"/>. The defaults are the
/// strictest supported configuration; every relaxation is an explicit, documented opt-out.
/// </summary>
public sealed record WindowsAppContainerOptions
{
    /// <summary>
    /// Launches workers as Less Privileged AppContainers (LPAC). LPAC tokens are not members of
    /// ALL APPLICATION PACKAGES, so they cannot read the many files, registry keys and RPC/COM
    /// endpoints Windows grants to every AppContainer (for example installs under Program Files).
    /// They can still read system binaries that grant ALL RESTRICTED APPLICATION PACKAGES.
    /// Default <see langword="true"/>.
    /// </summary>
    /// <remarks>
    /// Setting this to <see langword="false"/> selects a standard AppContainer. That is weaker: the
    /// worker can read everything granted to ALL APPLICATION PACKAGES, including other applications'
    /// installs, much of HKLM\SOFTWARE and every endpoint ACL'd for all AppContainers. Under LPAC,
    /// deploy the worker runtime into a host-owned directory that the backend can grant.
    /// </remarks>
    public bool UseLessPrivilegedAppContainer { get; init; } = true;

    /// <summary>
    /// Applies PROCESS_CREATION_CHILD_PROCESS_RESTRICTED so the worker cannot create child
    /// processes at all. Default <see langword="true"/>. When a worker legitimately needs children,
    /// disable this and bound the tree with <see cref="IsolationProfile.MaxProcesses"/>
    /// (the Job Object active-process limit; 1 also prevents children).
    /// </summary>
    public bool RestrictChildProcesses { get; init; } = true;

    /// <summary>
    /// Starts each worker on its own desktop, so it cannot draw over or read windows on the user's
    /// desktop. Default <see langword="true"/>. Job Object UI restrictions (clipboard, global atoms,
    /// USER handles, system parameters, display settings, desktop switching and ExitWindows) apply
    /// regardless of this setting.
    /// </summary>
    public bool UsePrivateDesktop { get; init; } = true;

    /// <summary>
    /// Host-controlled directory for the crash journal of active leases. Defaults to
    /// <c>%LOCALAPPDATA%\DotBoxD\WindowsIsolation</c>. Use the same value for
    /// <see cref="WindowsAppContainerBackend.RemoveOrphanedResources"/>. The backend refuses to grant
    /// workers access to it.
    /// </summary>
    public string? StateDirectory { get; init; }

    /// <summary>
    /// Upper bound on entries inspected per granted directory tree when a lease is created (links
    /// and baseline entries) and released (AppContainer entries left by the worker). Larger trees
    /// are rejected at launch. Default 100000.
    /// </summary>
    public int MaxTreeEntries { get; init; } = 100_000;

    internal string EffectiveStateDirectory => Path.GetFullPath(StateDirectory ?? Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DotBoxD", "WindowsIsolation"));
}
