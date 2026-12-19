using DotArena.Server.Operator;
using DotBoxD.Kernels.Model;
using DotBoxD.Services.Diagnostics;
using DotBoxD.Services.Peer;

namespace DotArena.Server.Plugins.Lifecycle;

/// <summary>
/// Peer options for an untrusted plugin connection: DotBoxD's plugin-boundary profile (bounded queue, decoded size,
/// protocol-error rate, teardown drain, stream count and stream memory), tightened to what DotArena's plugins need,
/// plus one addition: every handler exception is recorded for the operator, and only host-authored authorization and
/// validation messages are returned to the plugin. Anything else stays an opaque "Internal error."
/// </summary>
internal static class PluginPeerOptions
{
    public static RpcPeerOptions Create(string plugin, ArenaMetrics metrics) =>
        new(DotBoxD.Pushdown.Services.PluginPeerOptions.CreateDefault())
        {
            // Packages are at most 32K characters and extension arguments 64 KB, so 8 MB of buffered requests is plenty.
            MaxInboundBytes = 8 * 1024 * 1024,
            // Handlers run on the host's thread pool, so one plugin may keep at most this many busy at once.
            MaxConcurrentInboundDispatch = 8,
            // One worker process per supervisor: a second connection on the pipe is refused.
            MaxAcceptedPeers = 1,
            ExceptionTransformer = ex =>
            {
                // Every call that fails costs the host a dispatch, an exception and this log line, whatever made it
                // fail, so each one counts toward the plugin's failure budget.
                Interlocked.Increment(ref metrics.For(plugin).Denials);
                metrics.Fault(plugin + " rpc", ex.GetType().Name + ": " + ex.Message);
                return ex is UnauthorizedAccessException or SandboxValidationException or InvalidOperationException
                    ? RpcErrorInfo.FromException(ex)
                    : null;
            }
        };
}
