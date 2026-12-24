using DotArena.Contracts.Ipc;
using DotArena.Plugins.Bots.Behaviors;
using DotArena.Plugins.Bots.Runtime;
using DotArena.Plugins.Bots.Sensing;

namespace DotArena.Plugins.Bots;

/// <summary>
/// The bots worker. It never sees the authoritative world: it reads public state through typed RPC (<i>Call</i>),
/// receives host-filtered combat sightings (<i>React</i>), and can push its target selection down into the host
/// as a sandboxed batch operation (<i>Extend</i>). The host owns which bots exist; this worker only drives them.
/// </summary>
internal static class Program
{
    public static async Task<int> Main(string[] args)
    {
        if (args.Length < 1)
        {
            await Console.Error.WriteLineAsync("Usage: DotArena.Plugins.Bots <control-pipe> | --stdio");
            return 1;
        }

        var sightings = new SightingBoard();
        // An isolated worker talks over its authenticated standard streams; an unisolated one gets a pipe name.
        var transport = await PluginWorkerConnection.TryConnectIsolatedAsync(args);
        using var server = (transport is null ? BotsPluginServerBuilder.FromPipeName(args[0]) : BotsPluginServerBuilder.FromTransport(transport))
            .Setup(s =>
            {
                s.Bots.Extend<TargetSelectionKernel>();
                Reactions.Configure(s.Subscriptions, sightings);
            })
            .Build();
        await server.StartAsync();

        // The host provides the registry on the facade's own connection.
        var registry = server.Connection!.Get<IArenaPluginRegistry>();
        var accepted = await registry.OfferBotBehaviorsAsync([.. BotBrains.All]);
        await registry.ReportLogAsync($"bots: {accepted} behaviors registered; selection kernel shipped as sandboxed IR");

        using var shutdown = PluginLifetime.UntilShutdown(server.HoldUntilShutdownAsync);
        try
        {
            await new BotLoop(server, registry, sightings).RunAsync(shutdown.Token);
        }
        catch (OperationCanceledException) when (shutdown.IsCancellationRequested)
        {
        }

        return 0;
    }
}
