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

    private ViewerPanelSession(SandboxHost sandbox, UiSession session, UiPanel panel, string playerId)
    {
        _sandbox = sandbox;
        Session = session;
        Generation = panel.Generation;
        User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, playerId)], "DotArenaPlayerToken"));
        Authorizer = new ViewerAuthorizer(session.Id, playerId);
        RefreshEventId = panel.Package.Events.FirstOrDefault(e => e.Target == UiEventTarget.LocalKernel)?.Id;
    }

    public UiSession Session { get; }

    public long Generation { get; }

    public ClaimsPrincipal User { get; }

    public IUiInteractionAuthorizer Authorizer { get; }

    public int? RefreshEventId { get; }

    public static async Task<ViewerPanelSession> CreateAsync(ArenaRuntime runtime, UiPanel panel, string playerId, CancellationToken ct)
    {
        var sandbox = SandboxHost.Create(b => b
            .AddDefaultPureBindings()
            .AddBindingsFrom<IScannerUiBindings>(new ViewerScannerBindings(runtime, playerId)));
        try
        {
            var policy = SandboxPolicyBuilder.Create()
                .Grant(ArenaCapabilities.UiScanSummary, new { }, SandboxEffect.HostStateRead)
                .WithFuel(20_000)
                // Every viewer runs the panel's kernels on each refresh, so each run is kept small and short.
                .WithMaxHostCalls(16)
                .WithWallTime(TimeSpan.FromMilliseconds(25))
                .Build();
            var host = new UiHost(sandbox, policy, UiPanelRegistry.Policy);
            var session = await host.InstallAsync(panel.Package, new BlazorUiRenderer(UiPanelRegistry.Policy), remote: null, ct)
                .ConfigureAwait(false);
            return new ViewerPanelSession(sandbox, session, panel, playerId);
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

    private sealed class ViewerAuthorizer(Guid sessionId, string playerId) : IUiInteractionAuthorizer
    {
        public ValueTask<bool> AuthorizeAsync(ClaimsPrincipal user, UiSession session, UiInput input, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return ValueTask.FromResult(session.Id == sessionId && user.Identity?.Name == playerId);
        }
    }
}
