using DotArena.Contracts.Ipc;

namespace DotArena.Reactions.Plugin;

/// <summary>The generated plugin facade, as in the game's own plugins.</summary>
[GeneratePluginServer(Context = typeof(AdvisorPluginContext), ControlService = typeof(IArenaPluginControlService))]
public partial class AdvisorPluginServer : IArenaWorld;

/// <summary>What a lowered chain can use on the server: the world.</summary>
public sealed partial class AdvisorPluginContext;

/// <summary>The plugin worker: subscribes in the way one <see cref="Reaction"/> asks for and answers every event.</summary>
internal sealed class AdvisorPlugin(Reaction reaction)
{
    private readonly TaskCompletionSource<(IArenaWorldServer Server, IPlayerMessages Players)> _started =
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    public static async Task<int> RunAsync(string pipe, Reaction reaction)
    {
        var plugin = new AdvisorPlugin(reaction);
        using var server = AdvisorPluginServerBuilder.FromPipeName(pipe).Setup(plugin.Configure).Build();
        await server.StartAsync();
        plugin._started.SetResult((server, server.Connection!.Get<IPlayerMessages>()));
        using var shutdown = PluginLifetime.UntilShutdown(server.HoldUntilShutdownAsync);
        await Task.Delay(Timeout.Infinite, shutdown.Token).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        return 0;
    }

    private void Configure(IAdvisorPluginSetup setup)
    {
        switch (reaction)
        {
            case Reaction.CallsInTurn:
                Subscribe(setup.Subscriptions, WorldReader.InTurnAsync);
                break;
            case Reaction.CallsAtOnce:
                Subscribe(setup.Subscriptions, WorldReader.AtOnceAsync);
                break;
            case Reaction.PushdownCall:
                setup.Dots.Extend<AdviceKernel>();
                Subscribe(setup.Subscriptions, async (world, e) => await world.Dots.AdviseAsync(e.PlayerId, e.RequestId, e.Candidates));
                break;
            default:
                SubscribeEnriched(setup.Subscriptions);
                break;
        }
    }

    private void Subscribe(
        AdvisorPluginSubscriptionRegistry subscriptions, Func<IArenaWorldServer, AdviceRequestedEvent, Task<Advice>> read)
        => subscriptions.On<AdviceRequestedEvent>().RunLocal(e => Start(e.RequestId, world => read(world, e)));

    /// <summary>
    /// The enriched event. The body of the <c>Select</c> runs on the server, once per event, as verified IR; the
    /// worker receives the finished <see cref="Advice"/>. It is the same logic as in <see cref="WorldReader"/>.
    /// </summary>
    private void SubscribeEnriched(AdvisorPluginSubscriptionRegistry subscriptions)
        => subscriptions.On<AdviceRequestedEvent>()
            .Select(async (e, ctx) =>
            {
                var self = await ctx.World.Dots.GetPublicAsync(e.PlayerId);
                var ids = await ctx.World.Dots.NearbyAsync(e.PlayerId, 600);
                var considered = 0;
                var target = "";
                var crowd = 2147483647;
                var distance = 2147483647;
                foreach (var id in ids)
                {
                    if (considered < e.Candidates)
                    {
                        considered++;
                        var dot = await ctx.World.Dots.GetPublicAsync(id);
                        var around = await ctx.World.Dots.NearbyAsync(id, 200);
                        var dx = self.X - dot.X;
                        var dy = self.Y - dot.Y;
                        var dist = (dx * dx) + (dy * dy);
                        if (dot.Alive && (around.Count < crowd || (around.Count == crowd && dist < distance)))
                        {
                            target = dot.Id;
                            crowd = around.Count;
                            distance = dist;
                        }
                    }
                }

                return new Advice(e.RequestId, target, crowd, considered);
            })
            .RunLocal(advice => Start(advice.RequestId, async w =>
            {
                if (reaction == Reaction.EnrichedEventAndCall)
                {
                    await w.Dots.GetPublicAsync(advice.TargetId);
                }

                return advice;
            }));

    // An event handler has to return quickly, because the server waits for it before it counts the event as delivered.
    // The reaction itself therefore continues on its own.
    private void Start(int requestId, Func<IArenaWorldServer, Task<Advice>> read)
        => _ = Task.Run(async () =>
        {
            var (server, players) = await _started.Task;
            string text;
            try
            {
                var advice = await read(server);
                text = $"{advice.TargetId} {advice.Crowd} {advice.Considered}";
            }
            catch (Exception ex)
            {
                text = Program.FailurePrefix + ex.Message;
            }

            await players.SendAsync(requestId, text);
        });
}
