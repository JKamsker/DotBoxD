using DotBoxD.Services.Attributes;

namespace DotArena.Contracts.Ipc;

/// <summary>
/// Host -&gt; plugin callback for remote <c>RunLocal</c> terminals. The host runs the lowered
/// <c>Where</c>/<c>Select</c> chain in its sandbox and pushes only the encoded projection back to the plugin,
/// keyed by subscription id. The plugin provides this service; the host calls it over the same connection.
/// </summary>
[RpcService]
public interface IPluginEventCallback
{
    ValueTask OnEventAsync(string subscriptionId, ReadOnlyMemory<byte> projectedValue, CancellationToken ct = default);

    ValueTask<byte[]> OnResultAsync(string subscriptionId, ReadOnlyMemory<byte> contextValue, CancellationToken ct = default);
}
