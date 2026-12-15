using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.Versioning;
using DotBoxD.Capabilities;
using DotBoxD.Isolation;

namespace DotBoxD.Kernels.TestFixtures.WindowsProbe;

/// <summary>
/// Runs as an ordinary (non-isolated) host: launches an isolated worker with a writable grant,
/// then kills itself without any cleanup, leaving a profile, an ACL grant and a lease journal.
/// Kept in its own method so worker-mode probes never load DotBoxD.Isolation.
/// </summary>
[SupportedOSPlatform("windows10.0.16299")]
internal static class CrashHost
{
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static async Task<int> RunAsync(string stateDirectory, string writable)
    {
        var backend = new WindowsAppContainerBackend(new WindowsAppContainerOptions { StateDirectory = stateDirectory });
        var command = Path.Combine(Environment.SystemDirectory, "cmd.exe");
        var profile = new IsolationProfile("crash-host", AllowedReadPaths: [command], AllowedWritePaths: [writable], MaxProcesses: 1)
        {
            RequireAuthenticatedIpc = false
        };
        _ = await backend.LaunchAsync(new WorkerLaunchRequest(new PluginIdentity("crash-host", "1"), command, ["/d", "/q"]), profile);
        await Console.Out.WriteLineAsync("launched");
        await Console.Out.FlushAsync();
        using var self = Process.GetCurrentProcess();
        self.Kill();
        return 3;
    }
}
