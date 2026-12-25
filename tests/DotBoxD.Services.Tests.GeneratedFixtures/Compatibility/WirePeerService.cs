using System.Runtime.CompilerServices;

namespace DotBoxD.Services.Tests.GeneratedFixtures.Compatibility;

internal sealed class WirePeerService : IWirePeerService
{
    private volatile string _waitState = "idle";

    public Task<WirePeerValue> EchoAsync(WirePeerValue value, CancellationToken ct = default)
        => Task.FromResult(value);

    public Task FailAsync(string message, CancellationToken ct = default)
        => throw new InvalidOperationException(message);

    public async Task WaitUntilCanceledAsync(CancellationToken ct = default)
    {
        _waitState = "waiting";
        try
        {
            await Task.Delay(Timeout.Infinite, ct).ConfigureAwait(false);
        }
        finally
        {
            _waitState = "canceled";
        }
    }

    public Task<string> GetWaitStateAsync(CancellationToken ct = default) => Task.FromResult(_waitState);

    public IAsyncEnumerable<int> CountAsync(int count, CancellationToken ct = default) => Range(count, ct);

    public async IAsyncEnumerable<int> CountThenFailAsync(
        int count, [EnumeratorCancellation] CancellationToken ct = default)
    {
        await foreach (var value in Range(count, ct).ConfigureAwait(false))
        {
            yield return value;
        }

        throw new InvalidOperationException("stream failed");
    }

    public async Task<int> SumAsync(IAsyncEnumerable<int> values, CancellationToken ct = default)
    {
        var sum = 0;
        await foreach (var value in values.WithCancellation(ct).ConfigureAwait(false))
        {
            sum += value;
        }

        return sum;
    }

    public Task<IWirePeerSession> OpenSessionAsync(string name, CancellationToken ct = default)
        => Task.FromResult<IWirePeerSession>(new Session(name));

    internal static async IAsyncEnumerable<int> Range(
        int count, [EnumeratorCancellation] CancellationToken ct = default)
    {
        for (var value = 0; value < count; value++)
        {
            ct.ThrowIfCancellationRequested();
            yield return value;
            await Task.Yield();
        }
    }

    private sealed class Session(string name) : IWirePeerSession
    {
        public Task<string> GetNameAsync(CancellationToken ct = default) => Task.FromResult(name);
    }
}
