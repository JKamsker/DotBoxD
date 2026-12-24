using System.Runtime.CompilerServices;
using DotBoxD.Codecs.MessagePack;
using DotBoxD.Services.Exceptions;
using DotBoxD.Services.Peer;
using DotBoxD.Services.Tests.GeneratedFixtures.Limits;
using DotBoxD.Services.Tests.Support;
using Xunit;

namespace DotBoxD.Services.Tests.Peer;

/// <summary>
/// <see cref="RpcPeerOptions.MaxInboundDecodedElements"/> first bounded only inbound request arguments; an
/// untrusted remote could still expand a response to an outbound call, or an item of a stream it sends, into
/// millions of host objects. These pin the budget on every payload the peer decodes from the remote side.
/// </summary>
public sealed class RpcPeerInboundElementBudgetTests
{
    private const long Budget = 1_000;
    private const int OverBudget = 100_000;
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    [Fact]
    public async Task A_response_over_the_budget_fails_the_call_and_a_smaller_one_still_completes()
    {
        await using var pair = PeerPair.Start(callerOptions: Limited());
        var service = pair.Caller.Get<IElementBudgetService>();

        var error = await Assert.ThrowsAsync<ServiceProtocolException>(
            () => service.ArraysAsync(OverBudget).WaitAsync(Timeout));
        Assert.Contains("element budget", error.Message, StringComparison.Ordinal);

        Assert.Equal(10, (await service.ArraysAsync(10).WaitAsync(Timeout)).Length);
        Assert.True(pair.Caller.IsConnected);
    }

    [Fact]
    public async Task Over_budget_responses_count_toward_the_protocol_error_limit()
    {
        await using var pair = PeerPair.Start(
            callerOptions: new RpcPeerOptions
            {
                MaxInboundDecodedElements = Budget,
                MaxProtocolErrorsPerSecond = 1,
                RequestTimeout = Timeout,
            });
        var disconnected = new TaskCompletionSource<Exception?>(TaskCreationOptions.RunContinuationsAsynchronously);
        pair.Caller.Disconnected += (_, e) => disconnected.TrySetResult(e.Error);
        var service = pair.Caller.Get<IElementBudgetService>();

        for (var i = 0; i < 5 && !disconnected.Task.IsCompleted; i++)
        {
            await Assert.ThrowsAnyAsync<ServiceException>(() => service.ArraysAsync(OverBudget).WaitAsync(Timeout));
        }

        Assert.IsType<InvalidDataException>(await disconnected.Task.WaitAsync(Timeout));
    }

    [Fact]
    public async Task A_response_stream_item_over_the_budget_faults_the_stream()
    {
        await using var pair = PeerPair.Start(callerOptions: Limited());
        var protocolError = ObserveProtocolError(pair.Caller);
        var service = pair.Caller.Get<IElementBudgetService>();

        await using (var enumerator = service.StreamArrays(OverBudget, items: 3).GetAsyncEnumerator())
        {
            var error = await Assert.ThrowsAsync<ServiceProtocolException>(
                async () => await enumerator.MoveNextAsync().AsTask().WaitAsync(Timeout));
            Assert.Contains("element budget", error.Message, StringComparison.Ordinal);
        }

        Assert.Contains("element budget", await protocolError.WaitAsync(Timeout), StringComparison.Ordinal);
        Assert.Equal(3, await CountAsync(service.StreamArrays(10, items: 3)));
        Assert.True(pair.Caller.IsConnected);
    }

    [Fact]
    public async Task An_argument_stream_item_over_the_budget_faults_the_handlers_stream()
    {
        var handler = new ElementBudgetService();
        await using var pair = PeerPair.Start(callerOptions: null, providerOptions: Limited(), handler);
        var protocolError = ObserveProtocolError(pair.Provider);
        var service = pair.Caller.Get<IElementBudgetService>();

        await Assert.ThrowsAnyAsync<ServiceException>(
            () => service.CountItemsAsync(Items(OverBudget, 3)).WaitAsync(Timeout));

        // The faulted stream fails the handler's enumeration, or its claim when the item beat the handler.
        Assert.Contains("element budget", await protocolError.WaitAsync(Timeout), StringComparison.Ordinal);
        Assert.Equal(0, handler.CompletedCounts);
        Assert.Equal(3, await service.CountItemsAsync(Items(10, 3)).WaitAsync(Timeout));
        Assert.Equal(1, handler.CompletedCounts);
    }

    [Fact]
    public async Task Without_a_budget_large_responses_and_stream_items_still_decode()
    {
        await using var pair = PeerPair.Start(callerOptions: null, providerOptions: null);
        var service = pair.Caller.Get<IElementBudgetService>();

        Assert.Equal(OverBudget, (await service.ArraysAsync(OverBudget).WaitAsync(Timeout)).Length);
        Assert.Equal(2, await CountAsync(service.StreamArrays(OverBudget, items: 2)));
        Assert.Equal(2, await service.CountItemsAsync(Items(OverBudget, 2)).WaitAsync(Timeout));
    }

    private static RpcPeerOptions Limited() =>
        new() { MaxInboundDecodedElements = Budget, RequestTimeout = Timeout };

    private static Task<string> ObserveProtocolError(RpcPeer peer)
    {
        var observed = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        peer.ProtocolError += (_, e) => observed.TrySetResult(e.Message);
        return observed.Task;
    }

    private static async Task<int> CountAsync(IAsyncEnumerable<int[][]> items)
    {
        using var cts = new CancellationTokenSource(Timeout);
        var count = 0;
        await foreach (var _ in items.WithCancellation(cts.Token))
        {
            count++;
        }

        return count;
    }

    private static async IAsyncEnumerable<int[][]> Items(
        int count,
        int items,
        [EnumeratorCancellation] CancellationToken ct = default)
    {
        for (var i = 0; i < items; i++)
        {
            ct.ThrowIfCancellationRequested();
            await Task.Yield();
            yield return NewArrays(count);
        }
    }

    private static int[][] NewArrays(int count)
    {
        var arrays = new int[count][];
        Array.Fill(arrays, Array.Empty<int>());
        return arrays;
    }

    private sealed class PeerPair : IAsyncDisposable
    {
        private PeerPair(RpcPeer caller, RpcPeer provider)
        {
            Caller = caller;
            Provider = provider;
        }

        public RpcPeer Caller { get; }

        public RpcPeer Provider { get; }

        public static PeerPair Start(
            RpcPeerOptions? callerOptions,
            RpcPeerOptions? providerOptions = null,
            ElementBudgetService? service = null)
        {
            var serializer = new MessagePackRpcSerializer();
            var (callerConnection, providerConnection) = InMemoryPipe.CreateConnectionPair();
            var provider = RpcPeer
                .Over(providerConnection, serializer, providerOptions ?? new RpcPeerOptions { RequestTimeout = Timeout })
                .Provide<IElementBudgetService>(service ?? new ElementBudgetService())
                .Start();
            var caller = RpcPeer
                .Over(callerConnection, serializer, callerOptions ?? new RpcPeerOptions { RequestTimeout = Timeout })
                .Start();
            return new PeerPair(caller, provider);
        }

        public async ValueTask DisposeAsync()
        {
            await Caller.DisposeAsync();
            await Provider.DisposeAsync();
        }
    }

    private sealed class ElementBudgetService : IElementBudgetService
    {
        private int _completedCounts;

        public int CompletedCounts => Volatile.Read(ref _completedCounts);

        public Task<int[][]> ArraysAsync(int count, CancellationToken ct = default) =>
            Task.FromResult(NewArrays(count));

        public IAsyncEnumerable<int[][]> StreamArrays(int count, int items, CancellationToken ct = default) =>
            Items(count, items, ct);

        public async Task<int> CountItemsAsync(IAsyncEnumerable<int[][]> items, CancellationToken ct = default)
        {
            var count = 0;
            await foreach (var _ in items.WithCancellation(ct).ConfigureAwait(false))
            {
                count++;
            }

            Interlocked.Increment(ref _completedCounts);
            return count;
        }
    }
}
