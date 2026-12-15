using DotArena.Server.Operator;
using DotBoxD.Kernels.Model;
using DotBoxD.Services.Diagnostics;
using DotBoxD.Services.Peer;

namespace DotArena.Server.Plugins.Lifecycle;

/// <summary>
/// Peer options for an untrusted plugin connection. They mirror DotBoxD's bounded plugin-boundary profile and add
/// one thing: every handler exception is recorded for the operator, and only host-authored authorization and
/// validation messages are returned to the plugin. Anything else stays an opaque "Internal error."
/// </summary>
internal static class PluginPeerOptions
{
    public static RpcPeerOptions Create(string plugin, ArenaMetrics metrics) => new()
    {
        RequestTimeout = Timeout.InfiniteTimeSpan,
        // Cancellation stays on so a request the plugin abandons (for example a hold it re-issues after its
        // client-side request timeout) frees its dispatch slot instead of waiting until shutdown.
        DisableInboundRequestCancellation = false,
        InboundQueueCapacity = RpcPeerOptions.DefaultInboundQueueCapacity,
        // Packages are at most 512K characters and extension arguments 64 KB, so 8 MB of buffered requests is plenty.
        MaxInboundBytes = 8 * 1024 * 1024,
        // Handlers run on the host's thread pool, so one plugin may keep at most this many busy at once.
        MaxConcurrentInboundDispatch = 8,
        // One worker process per supervisor: a second connection on the pipe is refused.
        MaxAcceptedPeers = 1,
        ExceptionTransformer = ex =>
        {
            metrics.Fault(plugin + " rpc", ex.GetType().Name + ": " + ex.Message);
            return ex is UnauthorizedAccessException or SandboxValidationException or InvalidOperationException
                ? RpcErrorInfo.FromException(ex)
                : null;
        }
    };
}
