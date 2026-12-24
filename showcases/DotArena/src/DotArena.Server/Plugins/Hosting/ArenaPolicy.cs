using DotBoxD.Kernels;
using DotBoxD.Kernels.Policies;
using DotBoxD.Kernels.Sandbox;

namespace DotArena.Server.Plugins.Hosting;

/// <summary>
/// Least-privilege sandbox policy for one installed package. The host recomputes what the verified IR requires
/// (<c>PluginServer.GetRequiredCapabilities</c>) and grants a capability only if the plugin's configured grants
/// also allow it. Anything else — notably exact power — is simply not granted, so installation fails closed and
/// the operator panel records the denial. Every package is fuel-, host-call- and wall-time-bounded.
/// </summary>
public static class ArenaPolicy
{
    public static SandboxPolicy For(PluginGrants grants, IReadOnlyList<string> required, SandboxBudget budget)
    {
        var builder = SandboxPolicyBuilder.Create()
            .GrantLogging()
            .WithFuel(budget.Fuel)
            .WithMaxHostCalls(budget.MaxHostCalls)
            .WithMaxListLength(4096)
            .WithMaxTotalCollectionElements(budget.MaxCollectionElements)
            .WithWallTime(budget.WallTime);

        foreach (var capability in required.Distinct(StringComparer.Ordinal))
        {
            if (string.Equals(capability, RuntimeCapabilityIds.Async, StringComparison.Ordinal))
            {
                builder.AllowRuntimeAsync();
            }
            else if (grants.Allows(capability))
            {
                builder.Grant(capability, new { }, EffectOf(capability));
            }
        }

        return builder.Build();
    }

    /// <summary>Capabilities <paramref name="required"/> lists that <paramref name="grants"/> will not grant.</summary>
    public static IReadOnlyList<string> Missing(PluginGrants grants, IReadOnlyList<string> required)
        => [.. required.Where(c => c != RuntimeCapabilityIds.Async && !grants.Allows(c)).Distinct(StringComparer.Ordinal)];

    private static SandboxEffect EffectOf(string capability)
        => capability.Contains(".write.", StringComparison.Ordinal) || capability == ArenaCapabilities.ScanReveal
            ? SandboxEffect.HostStateWrite
            : SandboxEffect.HostStateRead;
}

/// <summary>Per-run sandbox budget for one kind of plugin package.</summary>
public sealed record SandboxBudget(long Fuel, int MaxHostCalls, long MaxCollectionElements, TimeSpan WallTime);

/// <summary>
/// Everything that bounds what one plugin can make the host do. Budgets are per kind because the code runs in
/// different places: perk hooks inside the tick, subscription filters once per published event, and server
/// extensions on the plugin's own RPC calls. The other limits cap how much a plugin can install, how much of the
/// host's CPU it may use over time, and how long the host waits for it.
/// </summary>
public sealed record ArenaLimits
{
    /// <summary>Perk result hooks run inside the tick, so each run gets a tiny budget.</summary>
    public SandboxBudget Hook { get; init; } = new(20_000, 16, 1_000, TimeSpan.FromMilliseconds(5));

    /// <summary>Subscription filters and projections run once per published event.</summary>
    public SandboxBudget Subscription { get; init; } = new(50_000, 32, 4_096, TimeSpan.FromMilliseconds(50));

    /// <summary>Server extensions (pushdown) run on the plugin's own calls and may loop over many dots.</summary>
    public SandboxBudget Extension { get; init; } = new(5_000_000, 100_000, 250_000, TimeSpan.FromSeconds(2));

    /// <summary>Plugin hook time allowed per tick before the engine defers the remaining perk evaluations.</summary>
    public TimeSpan PerkTickBudget { get; init; } = TimeSpan.FromMilliseconds(10);

    /// <summary>
    /// Kernels (hooks, subscriptions, extensions) one plugin session may install. Kept low enough that every
    /// plugin's entrypoints (two per event kernel) fit DotBoxD's shared compiled-code cache of 64 together, so
    /// one plugin cannot evict another's compiled kernels and force recompiles.
    /// </summary>
    public int MaxKernelsPerSession { get; init; } = 12;

    /// <summary>Largest argument payload a server-extension call may carry; checked before it is decoded.</summary>
    public int MaxExtensionArgumentBytes { get; init; } = 64 * 1024;

    /// <summary>Memory one worker process may use: enforced by the OS sandbox, or by sampling for a plain worker.</summary>
    public long WorkerMemoryBytes { get; init; } = 1024L * 1024 * 1024;

    /// <summary>Processes in one isolated worker's sandbox on Windows (the dotnet host runs the plugin in-process).</summary>
    public int WorkerMaxProcesses { get; init; } = 4;

    /// <summary>
    /// Tasks in one isolated worker's sandbox on Linux, where the limit counts threads as well as processes: the
    /// sandbox's own two processes plus every thread of the .NET runtime (GC, tiering, thread pool).
    /// </summary>
    public int WorkerMaxTasks { get; init; } = 64;

    /// <summary>
    /// CPUs one isolated worker may use, enforced by the OS sandbox (a cgroup quota on Linux, a Job Object rate cap on
    /// Windows). A worker that spins every thread it has still leaves the rest of the machine to the game loop.
    /// </summary>
    public double WorkerMaxCpus { get; init; } = 1;

    /// <summary>
    /// Bytes one isolated worker may store (<c>IsolationProfile.MaxScratchBytes</c>). A plugin worker needs no disk:
    /// with 0 its <c>/tmp</c> on Linux and its AppContainer data folder (its <c>TEMP</c>) on Windows are read-only to it.
    /// Windows accepts only 0; a positive value sizes the tmpfs on Linux and makes Windows launches fail.
    /// </summary>
    public long WorkerScratchBytes { get; init; }

    /// <summary>
    /// Frames per second the host reads from a worker; past it the host waits before reading on, so the worker is
    /// slowed down. Live play sends under 50; the deliberately chatty simple-API modes send thousands.
    /// Every frame costs the host a decode and a dispatch, so this bounds what a flood of cheap calls can cost.
    /// </summary>
    public int WorkerFramesPerSecond { get; init; } = Contracts.Ipc.PluginWorkerConnection.HostFramesPerSecond;

    /// <summary>
    /// Bytes per second the host reads from a worker on average, and in one burst, before it slows the worker down.
    /// Live play sends about 10 KB/s plus the packages at install. A byte can decode into a host object, so this also
    /// bounds how fast a worker can make the host allocate.
    /// </summary>
    public int WorkerBytesPerSecond { get; init; } = 1024 * 1024;

    public int WorkerBurstBytes { get; init; } = 4 * 1024 * 1024;

    /// <summary>Install calls one plugin session may make, successful or not. Each one parses and validates a package.</summary>
    public int MaxInstallAttemptsPerSession { get; init; } = 32;

    /// <summary>
    /// DotBoxD's own session limits, a backstop to <c>ArenaControlService</c>'s checks, in the given kernel id namespace
    /// (the plugin's name for a plugin session).
    /// </summary>
    public DotBoxD.Plugins.PluginSessionOptions SessionOptions(string? kernelIdNamespace) => new()
    {
        MaxOwnedKernels = MaxKernelsPerSession,
        MaxInstallAttempts = MaxInstallAttemptsPerSession,
        KernelIdNamespace = kernelIdNamespace
    };

    /// <summary>
    /// Largest package JSON the host will parse. The real plugins' packages are 2-7 KB; a limit sized to need keeps
    /// validation and compilation of a hostile package cheap.
    /// </summary>
    public int MaxPackageChars { get; init; } = 32 * 1024;

    /// <summary>IR functions one package may contain (the real packages have 1-2).</summary>
    public int MaxFunctionsPerPackage { get; init; } = 32;

    /// <summary>Live settings one package may declare, and characters one setting value may hold.</summary>
    public int MaxLiveSettingsPerPackage { get; init; } = 8;

    public int MaxLiveSettingChars { get; init; } = 1024;

    /// <summary>Perk hooks one plugin session may install (hooks run inside the tick).</summary>
    public int MaxHooksPerSession { get; init; } = 8;

    /// <summary>Server-extension runs one plugin may have executing at once.</summary>
    public int MaxConcurrentExtensionCalls { get; init; } = 2;

    /// <summary>Sandbox time per second a plugin's kernels may use; above it, a strike is recorded.</summary>
    public TimeSpan SandboxTimePerSecond { get; init; } = TimeSpan.FromMilliseconds(500);

    /// <summary>Consecutive over-budget seconds after which the plugin is stopped and marked quarantined.</summary>
    public int CostStrikes { get; init; } = 3;

    /// <summary>Failed sandbox runs per second (for example exhausted budgets) above which a strike is recorded.</summary>
    public int MaxFailuresPerSecond { get; init; } = 100;

    /// <summary>
    /// Sustained cost: host time a plugin may use over any <see cref="CostWindow"/>. It catches a plugin that bursts
    /// just under the strike rule and rests a second in between.
    /// </summary>
    public TimeSpan SandboxTimePerWindow { get; init; } = TimeSpan.FromSeconds(3);

    /// <summary>The sliding window <see cref="SandboxTimePerWindow"/> is measured over.</summary>
    public int CostWindow { get; init; } = 10;

    /// <summary>How long the host waits for a plugin to accept a pushed <c>RunLocal</c> event.</summary>
    public TimeSpan EventPushTimeout { get; init; } = TimeSpan.FromSeconds(2);

    /// <summary>
    /// Unanswered pushes after which a plugin is stopped. While one plugin holds a push, the same event reaches
    /// other plugins late, so a plugin that keeps doing it is taken out instead of slowing the others down.
    /// </summary>
    public int MaxEventPushTimeouts { get; init; } = 3;
}
