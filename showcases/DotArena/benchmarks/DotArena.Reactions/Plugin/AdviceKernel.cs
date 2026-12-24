namespace DotArena.Reactions.Plugin;

/// <summary>The same logic as <see cref="WorldReader"/>, run on the server when the plugin calls it.</summary>
[ServerExtension(typeof(IDotControl))]
public sealed partial class AdviceKernel
{
    private readonly IArenaWorld _world;

    public AdviceKernel(IArenaWorld world) => _world = world;

    [ServerExtensionMethod]
    public async ValueTask<Advice> AdviseAsync(string playerId, int requestId, int candidates, HookContext ctx)
    {
        var self = await _world.Dots.GetPublicAsync(playerId);
        var ids = await _world.Dots.NearbyAsync(playerId, 600);
        var considered = 0;
        var target = "";
        var crowd = 2147483647;
        var distance = 2147483647;
        foreach (var id in ids)
        {
            if (considered < candidates)
            {
                considered++;
                var dot = await _world.Dots.GetPublicAsync(id);
                var around = await _world.Dots.NearbyAsync(id, 200);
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

        return new Advice(requestId, target, crowd, considered);
    }
}
