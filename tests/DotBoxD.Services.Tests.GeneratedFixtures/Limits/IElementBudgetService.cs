using DotBoxD.Services.Attributes;

namespace DotBoxD.Services.Tests.GeneratedFixtures.Limits;

/// <summary>Returns and accepts payloads whose decoded size is chosen by the caller.</summary>
[RpcService]
public interface IElementBudgetService
{
    Task<int[][]> ArraysAsync(int count, CancellationToken ct = default);

    IAsyncEnumerable<int[][]> StreamArrays(int count, int items, CancellationToken ct = default);

    Task<int> CountItemsAsync(IAsyncEnumerable<int[][]> items, CancellationToken ct = default);
}
