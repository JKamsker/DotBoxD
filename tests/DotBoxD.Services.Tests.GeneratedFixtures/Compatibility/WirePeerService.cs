using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using DotBoxD.Services.Exceptions;

namespace DotBoxD.Services.Tests.GeneratedFixtures.Compatibility;

internal sealed class WirePeerService : IWirePeerService
{
    private readonly ConcurrentDictionary<string, string> _states = new(StringComparer.Ordinal);

    public Task<WirePeerValue> EchoAsync(WirePeerValue value, CancellationToken ct = default)
        => Task.FromResult(value);

    public Task FailAsync(string message, CancellationToken ct = default)
        => throw new InvalidOperationException(message);

    public async Task WaitUntilCanceledAsync(CancellationToken ct = default)
    {
        _states[nameof(WaitUntilCanceledAsync)] = "waiting";
        try
        {
            await Task.Delay(Timeout.Infinite, ct).ConfigureAwait(false);
        }
        finally
        {
            _states[nameof(WaitUntilCanceledAsync)] = "canceled";
        }
    }

    public Task<string> GetStateAsync(string method, CancellationToken ct = default)
        => Task.FromResult(_states.GetValueOrDefault(method, "idle"));

    public IAsyncEnumerable<int> CountAsync(int count, CancellationToken ct = default) => Range(count, ct);

    public async IAsyncEnumerable<int> CountForeverAsync([EnumeratorCancellation] CancellationToken ct = default)
    {
        try
        {
            await foreach (var value in Range(int.MaxValue, ct).ConfigureAwait(false))
            {
                yield return value;
            }
        }
        finally
        {
            _states[nameof(CountForeverAsync)] = "stopped";
        }
    }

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
        try
        {
            await foreach (var value in values.WithCancellation(ct).ConfigureAwait(false))
            {
                sum += value;
            }
        }
        catch (RemoteServiceException)
        {
            _states[nameof(SumAsync)] = "failed";
            throw;
        }

        return sum;
    }

    public async Task<int> TakeFirstAsync(IAsyncEnumerable<int> values, CancellationToken ct = default)
    {
        await foreach (var value in values.WithCancellation(ct).ConfigureAwait(false))
        {
            return value;
        }

        throw new InvalidOperationException("The upload was empty.");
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
