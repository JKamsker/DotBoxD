using DotBoxD.Services.Attributes;
using MessagePack;

namespace DotBoxD.Services.Tests.GeneratedFixtures.Compatibility;

/// <summary>Calls that together use every kind of frame the protocol defines.</summary>
[RpcService]
public interface IWirePeerService
{
    Task<WirePeerValue> EchoAsync(WirePeerValue value, CancellationToken ct = default);

    Task FailAsync(string message, CancellationToken ct = default);

    Task WaitUntilCanceledAsync(CancellationToken ct = default);

    /// <summary>What the service last recorded about a call, or "idle".</summary>
    Task<string> GetStateAsync(string method, CancellationToken ct = default);

    IAsyncEnumerable<int> CountAsync(int count, CancellationToken ct = default);

    IAsyncEnumerable<int> CountForeverAsync(CancellationToken ct = default);

    IAsyncEnumerable<int> CountThenFailAsync(int count, CancellationToken ct = default);

    Task<int> SumAsync(IAsyncEnumerable<int> values, CancellationToken ct = default);

    Task<int> TakeFirstAsync(IAsyncEnumerable<int> values, CancellationToken ct = default);

    Task<IWirePeerSession> OpenSessionAsync(string name, CancellationToken ct = default);
}

[RpcService]
public interface IWirePeerSession
{
    Task<string> GetNameAsync(CancellationToken ct = default);
}

[MessagePackObject]
public sealed class WirePeerValue
{
    [Key(0)]
    public int Number { get; set; }

    [Key(1)]
    public string? Text { get; set; }

    [Key(2)]
    public byte[] Data { get; set; } = [];
}
