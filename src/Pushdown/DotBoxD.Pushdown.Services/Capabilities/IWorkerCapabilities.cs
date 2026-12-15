using DotBoxD.Services.Attributes;

namespace DotBoxD.Pushdown.Services.Capabilities;

/// <summary>The caller supplies only resource names, data, or restricted IR. The host owns the session.</summary>
[RpcService(Name = "worker")]
public interface IWorkerCapabilities
{
    [RpcMethod(Name = "read", CapabilityId = "broker.read")]
    Task<string> ReadAsync(string name, CancellationToken ct = default);

    [RpcMethod(Name = "readBytes", CapabilityId = "broker.read")]
    Task<byte[]> ReadBytesAsync(string name, CancellationToken ct = default);

    [RpcMethod(Name = "write", CapabilityId = "broker.write")]
    Task WriteAsync(string name, string text, CancellationToken ct = default);

    [RpcMethod(Name = "writeBytes", CapabilityId = "broker.write")]
    Task WriteBytesAsync(string name, byte[] contents, CancellationToken ct = default);

    [RpcMethod(Name = "get", CapabilityId = "broker.get")]
    Task<string> GetAsync(string url, CancellationToken ct = default);

    [RpcMethod(Name = "execute", CapabilityId = "kernel.execute")]
    Task<string> ExecuteAsync(string moduleJson, CancellationToken ct = default);
}
