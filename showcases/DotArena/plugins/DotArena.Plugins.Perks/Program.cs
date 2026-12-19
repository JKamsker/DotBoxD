using DotArena.Contracts.Ipc;
using DotArena.Plugins.Perks.Perks;
using DotArena.Plugins.Perks.Scanner;
using DotBoxD.UI;

namespace DotArena.Plugins.Perks;

/// <summary>
/// The perks worker, from the plugin author's seat:
/// <list type="number">
///   <item><c>Setup</c> records sandboxed perk rules (result hooks) and the Scanner server extension;
///   <c>StartAsync</c> ships them to the host as verified IR.</item>
///   <item>The registry, provided by the host on the same connection, receives the perk catalog and the Scanner
///   HUD panel.</item>
///   <item>A deliberately unauthorized probe shows the host denying exact-power reads.</item>
///   <item>A slow loop asks the host to publish Scanner hints via the pushed-down kernel.</item>
/// </list>
/// </summary>
internal static class Program
{
    private const int ScanRadius = 450;
    private const int MaxHintsPerHolder = 8;

    public static async Task<int> Main(string[] args)
    {
        if (args.Length < 1)
        {
            await Console.Error.WriteLineAsync("Usage: DotArena.Plugins.Perks <control-pipe> | --stdio");
            return 1;
        }

        // An isolated worker talks over its authenticated standard streams; an unisolated one gets a pipe name.
        var transport = await PluginWorkerConnection.TryConnectIsolatedAsync(args);
        using var server = (transport is null ? PerksPluginServerBuilder.FromPipeName(args[0]) : PerksPluginServerBuilder.FromTransport(transport))
            .Setup(s =>
            {
                PerkRules.Register(s.Hooks);
                s.Dots.Extend<ScannerKernel>();
            })
            .Build();
        await server.StartAsync();

        // The host provides the registry on the facade's own connection.
        var registry = server.Connection!.Get<IArenaPluginRegistry>();
        var approved = await registry.OfferPerksAsync(PerkCatalog.All);
        await registry.OfferUiPanelAsync(PerkCatalog.Scanner, UiPackageJson.Export(ScannerPanel.Package(), new UiPolicy()));
        await registry.ReportLogAsync($"perks: {PerkCatalog.All.Length} offered, {approved} approved; rules installed as sandboxed IR");

        await UnauthorizedProbe.RunAsync(server, registry);

        using var shutdown = PluginLifetime.UntilShutdown(server.HoldUntilShutdownAsync);
        await ScanLoopAsync(server, registry, shutdown.Token);
        return 0;
    }

    private static async Task ScanAsync(IArenaWorldServer server, IArenaPluginRegistry registry, string[] holders, CancellationToken ct)
    {
        try
        {
            // One round trip; the loop over holders and nearby dots runs host-side as sandboxed IR.
            await server.Dots.ScanAsync([.. holders], ScanRadius, MaxHintsPerHolder);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            // A failed scan (e.g. an exhausted sandbox budget) only skips this round of hints.
            await registry.ReportLogAsync("perks: scan failed: " + ex.Message, ct);
        }
    }

    private static async Task ScanLoopAsync(IArenaWorldServer server, IArenaPluginRegistry registry, CancellationToken ct)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(750));
        try
        {
            while (await timer.WaitForNextTickAsync(ct))
            {
                var holders = await registry.GetPerkHoldersAsync(PerkCatalog.Scanner, ct);
                if (holders.Length > 0)
                {
                    await ScanAsync(server, registry, holders, ct);
                }
            }
        }
        catch (Exception) when (ct.IsCancellationRequested)
        {
            // The host released the hold or the connection dropped: a normal stop.
        }
    }
}
