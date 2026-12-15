namespace DotArena.Plugins.Perks.Scanner;

/// <summary>
/// A plugin-defined batch operation grafted onto <see cref="IDotControl"/> (<i>Extend</i> / pushdown). The worker
/// calls <c>server.Dots.ScanAsync(holders, radius, maxHints)</c> once; the kernel then runs host-side as validated
/// IR, looping over every Scanner holder with local (in-process) world reads.
/// <para>The interesting part is what never leaves the host: <see cref="IDotControl.RevealBandAsync"/> makes the HOST
/// compute the weaker/similar/stronger band from hidden power and deliver it to that player's client. This kernel
/// (and therefore this plugin) only learns how many hints were published — never a band, never a power.</para>
/// </summary>
[ServerExtension(typeof(IDotControl))]
public sealed partial class ScannerKernel
{
    private readonly IArenaWorld _world;

    public ScannerKernel(IArenaWorld world) => _world = world;

    [ServerExtensionMethod]
    public async ValueTask<int> ScanAsync(List<string> observerIds, int radius, int maxHints, HookContext ctx)
    {
        var revealed = 0;
        foreach (var observerId in observerIds)
        {
            var nearby = await _world.Dots.NearbyAsync(observerId, radius);
            var shown = 0;
            foreach (var dotId in nearby)
            {
                if (shown < maxHints)
                {
                    var published = await _world.Dots.RevealBandAsync(dotId, observerId);
                    if (published)
                    {
                        shown++;
                    }
                }
            }

            revealed += shown;
        }

        return revealed;
    }
}
