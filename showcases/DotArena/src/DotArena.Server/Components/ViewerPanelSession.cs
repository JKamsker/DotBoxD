using System.Security.Claims;
using DotArena.Contracts.Ui;
using DotArena.Server.Game;
using DotArena.Server.Plugins.State;
using DotBoxD.Hosting.Execution;
using DotBoxD.Kernels.Policies;
using DotBoxD.Kernels.Sandbox;
using DotBoxD.UI;
using DotBoxD.UI.Blazor;
using DotBoxD.UI.Runtime;

namespace DotArena.Server.Components;

/// <summary>
/// One viewer's instance of a plugin-contributed panel. The panel's lowered UI kernels run in a sandbox whose
/// ONLY bindings answer questions about this viewer's own Scanner hints; the plugin assembly is never loaded,
/// and the browser can only send the fixed semantic inputs the trusted renderer exposes.
/// </summary>
public sealed class ViewerPanelSession : IAsyncDisposable
{
    private readonly SandboxHost _sandbox;

    /// <summary>One deadline for a whole refresh: the event kernel and every binding kernel it re-runs.</summary>
    public static readonly TimeSpan RefreshDeadline = TimeSpan.FromMilliseconds(100);

    /// <summary>Wall time one kernel run gets in a viewer's session: every viewer runs them on each refresh.</summary>
    public static readonly TimeSpan KernelWallTime = TimeSpan.FromMilliseconds(25);

    // The trial install asks whether a package works, not whether this machine is fast right now: its first, cold
    // run gets plenty of time (fuel and host calls still bound the work), or a busy host would refuse a good panel.
    private static readonly TimeSpan ProbeTime = TimeSpan.FromSeconds(5);

    private ViewerPanelSession(SandboxHost sandbox, UiSession session, UiPackage package, long generation, string playerId)
    {
        _sandbox = sandbox;
        Session = session;
        Generation = generation;
        User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, playerId)], "DotArenaPlayerToken"));
        Authorizer = new ViewerAuthorizer(session.Id, playerId);
        RefreshEventId = package.Events.FirstOrDefault(e => e.Target == UiEventTarget.LocalKernel)?.Id;
    }

    public UiSession Session { get; }

    public long Generation { get; }

    public ClaimsPrincipal User { get; }

    public IUiInteractionAuthorizer Authorizer { get; }

    public int? RefreshEventId { get; }

    public static Task<ViewerPanelSession> CreateAsync(ArenaRuntime runtime, UiPanel panel, string playerId, CancellationToken ct)
        => InstallAsync(panel.Package, panel.Generation, playerId, new ViewerScannerBindings(runtime, playerId), KernelWallTime, ct);

    /// <summary>
    /// Installs <paramref name="package"/> the way a viewer would, against bindings that answer zero, and runs its
    /// refresh once. Returns why it cannot be used, or <see langword="null"/>. An offer is only accepted after this,
    /// so a package that fails to install or to refresh is refused once, when it is offered, instead of failing
    /// separately in every viewer's session.
    /// </summary>
    public static async Task<string?> ProbeAsync(UiPackage package, CancellationToken ct)
    {
        try
        {
            await using var probe = await InstallAsync(package, generation: 0, "probe", new NoHints(), ProbeTime, ct).ConfigureAwait(false);
            await probe.RefreshAsync(ct, ProbeTime).ConfigureAwait(false);
            return null;
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            return ex is OperationCanceledException ? "the panel's refresh did not finish in time" : ex.Message;
        }
    }

    /// <summary>Runs the panel's refresh event, if it has one, under <see cref="RefreshDeadline"/>.</summary>
    public async Task RefreshAsync(CancellationToken ct, TimeSpan? within = null)
    {
        if (RefreshEventId is not { } refresh)
        {
            return;
        }

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(within ?? RefreshDeadline);
        await Session.DispatchAsync(refresh, deadline.Token).ConfigureAwait(false);
    }

    private static async Task<ViewerPanelSession> InstallAsync(
        UiPackage package, long generation, string playerId, IScannerUiBindings bindings, TimeSpan kernelWallTime, CancellationToken ct)
    {
        var sandbox = SandboxHost.Create(b => b
            .AddDefaultPureBindings()
            .AddBindingsFrom<IScannerUiBindings>(bindings));
        try
        {
            var policy = SandboxPolicyBuilder.Create()
                .Grant(ArenaCapabilities.UiScanSummary, new { }, SandboxEffect.HostStateRead)
                .WithFuel(20_000)
                // Every viewer runs the panel's kernels on each refresh, so each run is kept small and short.
                .WithMaxHostCalls(16)
                .WithWallTime(kernelWallTime)
                .Build();
            var host = new UiHost(sandbox, policy, UiPanelRegistry.Policy);
            var session = await host.InstallAsync(package, new BlazorUiRenderer(UiPanelRegistry.Policy), remote: null, ct)
                .ConfigureAwait(false);
            return new ViewerPanelSession(sandbox, session, package, generation, playerId);
        }
        catch
        {
            sandbox.Dispose();
            throw;
        }
    }

    public async ValueTask DisposeAsync()
    {
        await Session.DisposeAsync().ConfigureAwait(false);
        _sandbox.Dispose();
    }

    /// <summary>Per-viewer host bindings: counts of this player's own unexpired Scanner hints.</summary>
    private sealed class ViewerScannerBindings(ArenaRuntime runtime, string playerId) : IScannerUiBindings
    {
        public int Weaker() => Summary().Weaker;

        public int Similar() => Summary().Similar;

        public int Stronger() => Summary().Stronger;

        private (int Weaker, int Similar, int Stronger) Summary()
            => runtime.Hints.Summary(playerId, runtime.World.Snapshot.Tick);
    }

    private sealed class NoHints : IScannerUiBindings
    {
        public int Weaker() => 0;

        public int Similar() => 0;

        public int Stronger() => 0;
    }

    private sealed class ViewerAuthorizer(Guid sessionId, string playerId) : IUiInteractionAuthorizer
    {
        public ValueTask<bool> AuthorizeAsync(ClaimsPrincipal user, UiSession session, UiInput input, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return ValueTask.FromResult(session.Id == sessionId && user.Identity?.Name == playerId);
        }
    }
}
