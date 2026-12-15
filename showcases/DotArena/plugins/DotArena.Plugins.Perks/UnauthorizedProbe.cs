using DotArena.Contracts.Ipc;

namespace DotArena.Plugins.Perks;

/// <summary>
/// Demonstrates the capability boundary from the plugin's side. Both attempts to read a dot's exact hidden power
/// are expected to fail: the sandboxed probe is rejected at install because the host never grants
/// <see cref="ArenaCapabilities.ExactPower"/> to plugin sessions, and the direct RPC call is rejected by the
/// host's per-connection authorization. The host counts both denials on the operator panel.
/// </summary>
internal static class UnauthorizedProbe
{
    public static async Task RunAsync(IArenaWorldServer server, IArenaPluginRegistry registry)
    {
        const string target = "d-1";
        try
        {
            var power = await server.InvokeAsync(async (IArenaWorld world) =>
            {
                var dot = world.Dots.Get("d-1");
                return await dot.GetExactPowerAsync();
            });
            await registry.ReportLogAsync($"probe: UNEXPECTED sandboxed exact power read succeeded ({power})");
        }
        catch (Exception ex)
        {
            await registry.ReportLogAsync("probe: sandboxed exact-power read denied as expected: " + FirstLine(ex.Message));
        }

        try
        {
            await using var dot = server.Dots.Get(target);
            var power = await dot.GetExactPowerAsync();
            await registry.ReportLogAsync($"probe: UNEXPECTED RPC exact power read succeeded ({power})");
        }
        catch (Exception ex)
        {
            await registry.ReportLogAsync("probe: RPC exact-power read denied as expected: " + FirstLine(ex.Message));
        }
    }

    private static string FirstLine(string message)
    {
        var line = message.Split('\n')[0].Trim();
        return line.Length <= 160 ? line : line[..160];
    }
}
