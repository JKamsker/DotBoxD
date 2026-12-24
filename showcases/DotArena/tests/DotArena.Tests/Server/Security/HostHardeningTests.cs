using DotArena.Contracts;
using DotArena.Contracts.Ipc;
using DotArena.Server.Operator;
using DotArena.Server.Plugins.Hosting;
using DotArena.Server.Plugins.Services;
using DotArena.Server.Plugins.State;
using DotBoxD.Kernels;
using DotBoxD.Kernels.Model;
using DotBoxD.Kernels.Sandbox;
using DotBoxD.Plugins;
using DotBoxD.Plugins.Indexing;

namespace DotArena.Tests.Server.Security;

// What one plugin can do to the operator and to other plugins through the host's own services.
public sealed class HostHardeningTests
{
    // System.Text.Json refuses NaN and infinity, so one stored report used to break the operator's state endpoint.
    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(-1d)]
    public async Task A_sensing_report_the_operator_page_cannot_show_is_not_kept(double elapsedMs)
    {
        var fixture = await ServerFixture.CreateAsync(("a", 100, 100, 100));
        var registry = Registry(fixture, "bots", ArenaCapabilities.BotIntent);

        await registry.ReportSensingAsync(new SensingReport(SensingModes.BatchedRpc, 1, 1, 1, elapsedMs, 1, 1));

        Assert.Empty(fixture.Metrics.LiveSensing);
        Assert.Null(SensingReports.Sane(new SensingReport(SensingModes.BatchedRpc, 1, 1, 1, elapsedMs, 1, 1)));
        Assert.Equal(0, SensingReports.Sane(new SensingReport(SensingModes.BatchedRpc, -5, 1, 1, 1, 1, 1))!.Bots);
    }

    [Fact]
    public async Task Only_a_bot_plugin_may_report_sensing_and_only_a_perk_provider_may_offer_perks()
    {
        var fixture = await ServerFixture.CreateAsync(("a", 100, 100, 100));
        var perks = Registry(fixture, "perks", ArenaCapabilities.PerkOffer);
        var bots = Registry(fixture, "bots", ArenaCapabilities.BotIntent);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => perks.ReportSensingAsync(new SensingReport(SensingModes.BatchedRpc, 1, 1, 1, 1, 1, 1)).AsTask());
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => bots.OfferPerksAsync([ServerFixture.Scanner]).AsTask());
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => bots.OfferUiPanelAsync("scanner", "{}").AsTask());

        Assert.Empty(fixture.Metrics.LiveSensing);
        Assert.Empty(fixture.Perks.All());
    }

    // With every offered perk approved automatically, a re-offer (or a plugin restart) used to undo the operator's revoke.
    [Fact]
    public void A_revoked_perk_stays_revoked_until_the_operator_approves_it_again()
    {
        var catalog = new PerkCatalog(["*"]);
        catalog.Offer("perks", [ServerFixture.Scanner]);
        Assert.True(catalog.IsActive("scanner"));

        catalog.SetApproved("scanner", approved: false);
        catalog.Offer("perks", [ServerFixture.Scanner with { Description = "changed" }]);
        Assert.False(catalog.IsActive("scanner"));

        catalog.RemoveOwner("perks");
        catalog.Offer("perks", [ServerFixture.Scanner]);
        Assert.False(catalog.IsActive("scanner"));

        catalog.SetApproved("scanner", approved: true);
        Assert.True(catalog.IsActive("scanner"));
    }

    [Fact]
    public void Ids_that_only_look_like_another_id_and_null_entries_are_not_accepted()
    {
        var catalog = new PerkCatalog(["*"]);
        var fixture = new BotDirector(null!, new DotArena.Server.Game.SimulationGate(), new ArenaMetrics());

        Assert.Equal(1, catalog.Offer("evil", [new PerkDescriptor("armor\n", "Armor", ""), null!, new PerkDescriptor("real", "Real", "")]));
        Assert.Equal(["real"], catalog.All().Select(p => p.Perk.Id));
        Assert.Equal(0, fixture.RegisterBehaviors("evil", ["hunter\n"]));
    }

    [Fact]
    public void Text_from_a_plugin_cannot_carry_terminal_control_sequences_into_the_console_or_the_log()
    {
        var hostile = "ok\u001b[2J\u001b]0;title\u0007\u009b1A\u202Egnp.exe\ttab";

        var printed = ArenaMetrics.Trim(hostile);
        var log = new BoundedLog(20);
        log.Add("perks: " + hostile);

        Assert.Equal("ok?[2J?]0;title??1A?gnp.exe tab", printed);
        Assert.Equal("a?b?c", PlainText.Clean("a\u200Bb\uFEFFc"));
        Assert.DoesNotContain(log.Snapshot(), line => line.Any(c => char.IsControl(c) || c == '\u202E'));
    }

    // Each plugin's session gets its own kernel id namespace, its configured name, so a plugin that starts first cannot
    // take the ids of one that has not installed yet: both sessions install the same id without meeting.
    [Fact]
    public async Task Each_plugin_installs_in_its_own_kernel_id_namespace()
    {
        var limits = new ArenaLimits();
        using var server = PluginServer.Create(sessionOptions: limits.SessionOptions(kernelIdNamespace: null));
        var owners = new KernelOwners();
        using var squatter = server.CreateSession(limits.SessionOptions("bots"));
        using var owner = server.CreateSession(limits.SessionOptions("perks"));
        owners.Register(squatter, "bots");
        owners.Register(owner, "perks");
        var package = ExtensionPackage();

        var taken = await squatter.InstallServerExtensionAsync(package);
        var installed = await owner.InstallServerExtensionAsync(package);

        Assert.Equal(limits.MaxKernelsPerSession, limits.SessionOptions("perks").MaxOwnedKernels);
        Assert.Equal(limits.MaxInstallAttemptsPerSession, limits.SessionOptions("perks").MaxInstallAttempts);
        Assert.False(taken.IsRevoked);
        Assert.Equal("perks", owners.NameOf(installed));
        Assert.True(owner.TryGetOwned(package.Manifest.PluginId, out var mine));
        Assert.Same(installed, mine);
        Assert.Same(taken, server.Kernels.Get("bots", package.Manifest.PluginId));
    }

    // Cleanup removes what a plugin registered while its connection is still being torn down, so a call that is
    // still running on that connection must not be able to put it back.
    [Fact]
    public async Task A_closed_session_can_no_longer_register_anything()
    {
        var fixture = await ServerFixture.CreateAsync(("a", 100, 100, 100));
        var perks = Registry(fixture, "perks", ArenaCapabilities.PerkOffer);
        var bots = Registry(fixture, "bots", ArenaCapabilities.BotIntent);
        perks.Close();
        bots.Close();

        await Assert.ThrowsAsync<InvalidOperationException>(() => perks.OfferPerksAsync([ServerFixture.Scanner]).AsTask());
        await Assert.ThrowsAsync<InvalidOperationException>(() => bots.OfferBotBehaviorsAsync(["hunter"]).AsTask());
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => bots.ReportSensingAsync(new SensingReport(SensingModes.BatchedRpc, 1, 1, 1, 1, 1, 1)).AsTask());

        Assert.Empty(fixture.Perks.All());
        Assert.Empty(fixture.Metrics.LiveSensing);
    }

    // An unanswered comparison left the bot plugin exempt from the cost guard during every later pause.
    [Fact]
    public async Task The_cost_guard_exemption_ends_with_the_comparison_pause()
    {
        var fixture = await ServerFixture.CreateAsync(("a", 100, 100, 100));
        fixture.Bots.RegisterBehaviors("bots", ["hunter"]);
        fixture.Bots.RequestComparison();
        Assert.True(fixture.Bots.IsComparing("bots"));

        fixture.Gate.Pause("operator", TimeSpan.FromSeconds(60));

        Assert.False(fixture.Bots.IsComparing("bots"));
        Assert.StartsWith("failed", fixture.Metrics.LastComparison!.Status, StringComparison.Ordinal);
        fixture.Bots.RequestComparison();
        Assert.True(fixture.Bots.IsComparing("bots"));
    }

    // One event is delivered to every plugin's handlers in turn, so a plugin that never answers its pushes made the
    // next plugin wait out the deadline for every event.
    [Fact]
    public async Task A_plugin_that_ignores_a_push_is_not_waited_for_again_and_the_incident_is_counted_once()
    {
        using var server = PluginServer.Create();
        long waited = 0;
        var wiring = new KernelWiring(
            server, new EventIndexRegistry(), new SilentCallback(), TimeSpan.FromMilliseconds(50), ticks => Interlocked.Add(ref waited, ticks));

        var started = System.Diagnostics.Stopwatch.GetTimestamp();
        var inFlight = Enumerable.Range(0, 4).Select(_ => wiring.PushAsync("s", default, CancellationToken.None).AsTask()).ToArray();
        foreach (var push in inFlight)
        {
            await Assert.ThrowsAsync<TimeoutException>(() => push);
        }

        var elapsed = System.Diagnostics.Stopwatch.GetElapsedTime(started);
        var charged = Interlocked.Read(ref waited);
        var refused = await Assert.ThrowsAsync<TimeoutException>(() => wiring.PushAsync("s", default, CancellationToken.None).AsTask());

        Assert.Equal(1, wiring.PushTimeouts);
        // The four pushes waited at the same time: the plugin is charged for that time once, not four times. Each alone
        // waited at least the 50 ms deadline, so four charges would exceed the time that passed, however slow the machine.
        Assert.InRange(System.Diagnostics.Stopwatch.GetElapsedTime(0, charged), TimeSpan.FromMilliseconds(40), elapsed);
        // The next push is dropped without asking the plugin, so nothing more is charged.
        Assert.Contains("not accepting pushed events", refused.Message, StringComparison.Ordinal);
        Assert.Equal(charged, Interlocked.Read(ref waited));
    }

    // A one-function server extension, the smallest package a session can install without registered events.
    private static PluginPackage ExtensionPackage()
    {
        var span = new SourceSpan(1, 1);
        var function = new SandboxFunction(
            "Echo", IsEntrypoint: true, [new Parameter("x", SandboxType.I32)], SandboxType.I32,
            [new ReturnStatement(new VariableExpression("x", span), span)]);
        var module = new SandboxModule(
            "echo", SemVersion.One, SemVersion.One, [], [function],
            new Dictionary<string, string> { ["pluginId"] = "echo", ["kernel"] = "EchoKernel" });
        var manifest = new PluginManifest("echo", "IEcho", ExecutionMode.Auto, ["Cpu"], [], []) { RpcEntrypoint = "Echo" };
        return PluginPackage.Create(manifest, module, new KernelEntrypoints("Echo", "Echo"));
    }

    private static ArenaRegistryService Registry(ServerFixture fixture, string plugin, params string[] capabilities)
        => new(new PluginGrants(plugin, capabilities), fixture.Services, new UiPanelRegistry(fixture.Perks));

    private sealed class SilentCallback : IPluginEventCallback
    {
        public async ValueTask OnEventAsync(string subscriptionId, ReadOnlyMemory<byte> projectedValue, CancellationToken ct = default)
            => await Task.Delay(Timeout.Infinite, ct);

        public ValueTask<byte[]> OnResultAsync(string subscriptionId, ReadOnlyMemory<byte> contextValue, CancellationToken ct = default)
            => throw new NotSupportedException();
    }
}
