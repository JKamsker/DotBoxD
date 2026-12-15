using DotArena.Contracts.Events;
using DotArena.Plugins.Bots.Behaviors;

namespace DotArena.Plugins.Bots.Runtime;

/// <summary>
/// <i>React</i>: the Opportunist's event pipeline. The <c>Where</c> filter and the <c>Select</c> projection are
/// lowered to verified IR and run host-side on every combat; only a <see cref="WeakenedSighting"/> for fights the
/// defender survived crosses IPC. <c>RunLocal</c> is the one native delegate, and it runs here in the worker.
/// </summary>
internal static class Reactions
{
    public static void Configure(BotsPluginSubscriptionRegistry subscriptions, SightingBoard sightings)
    {
        ArgumentNullException.ThrowIfNull(subscriptions);
        ArgumentNullException.ThrowIfNull(sightings);

        subscriptions.On<CombatResolvedEvent>()
            .Where(e => !e.DefenderKilled)
            .Select(e => new WeakenedSighting(e.DefenderId, e.X, e.Y))
            .RunLocal(sighting => sightings.Observe(sighting));
    }
}
