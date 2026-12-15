using System.Buffers;
using DotBoxD.Services.Serialization;
using DotBoxD.Services.Server;

namespace DotBoxD.Services.Tests.Server;

internal sealed class CountingDispatcher(string serviceName) : IServiceDispatcher, INonStreamingServiceDispatcher
{
    public string ServiceName { get; } = serviceName;

    public int Calls { get; private set; }

    public Task DispatchAsync(
        string method,
        ReadOnlyMemory<byte> payload,
        ISerializer serializer,
        IInstanceRegistry registry,
        IBufferWriter<byte> output,
        CancellationToken ct = default)
    {
        Calls++;
        return Task.CompletedTask;
    }
}

internal sealed class CapabilityCountingDispatcher(string serviceName, string capabilityId) :
    IServiceDispatcher,
    INonStreamingServiceDispatcher,
    ICapabilityMetadataDispatcher
{
    public string ServiceName { get; } = serviceName;

    public string CapabilityId { get; } = capabilityId;

    public int Calls { get; private set; }

    public bool TryGetCapabilityId(string methodName, out string? capabilityId)
    {
        capabilityId = methodName == "Run" ? CapabilityId : null;
        return capabilityId is not null;
    }

    public Task DispatchAsync(
        string method,
        ReadOnlyMemory<byte> payload,
        ISerializer serializer,
        IInstanceRegistry registry,
        IBufferWriter<byte> output,
        CancellationToken ct = default)
    {
        Calls++;
        return Task.CompletedTask;
    }
}
