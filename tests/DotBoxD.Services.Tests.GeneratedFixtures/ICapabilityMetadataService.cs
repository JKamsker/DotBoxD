using DotBoxD.Services.Attributes;

namespace DotBoxD.Services.Tests.GeneratedFixtures;

public interface ICapabilityMetadataBase
{
    [RpcMethod(CapabilityId = "cap.base")]
    Task<int> BaseAsync(int value, CancellationToken ct = default);
}

[RpcService]
public interface ICapabilityMetadataService : ICapabilityMetadataBase
{
    [RpcMethod(CapabilityId = "cap.valuetask")]
    ValueTask<int> ValueAsync(int value, CancellationToken ct = default);

    [RpcMethod(CapabilityId = "cap.noresponse")]
    ValueTask FireAsync(CancellationToken ct = default);

    [RpcMethod(Name = "stream", CapabilityId = "cap.stream")]
    IAsyncEnumerable<int> StreamAsync(CancellationToken ct = default);

    [RpcMethod(CapabilityId = "cap.nested")]
    Task<ICapabilityMetadataChild> OpenAsync(CancellationToken ct = default);

    Task<int> UngatedAsync(CancellationToken ct = default);
}

[RpcService]
public interface ICapabilityMetadataChild
{
    [RpcMethod(CapabilityId = "cap.child")]
    Task<int> ReadAsync(CancellationToken ct = default);
}
