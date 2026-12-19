using System.Buffers;
using DotBoxD.Services.Buffers;
using DotBoxD.Services.Peer;
using DotBoxD.Services.Serialization;
using DotBoxD.Services.Server;
using DotBoxD.Services.Tests.Support;
using Xunit;
using static DotBoxD.Services.Tests.Coverage.Core.CoreInternalScenarioTestSupport;

namespace DotBoxD.Services.Tests.Peer;

/// <summary>
/// Regression: after the remote side closed, the read loop awaited every in-flight inbound handler before
/// raising <see cref="RpcPeer.Disconnected"/>. A handler that ignores cancellation therefore postponed the
/// event (and everything hosts hang off it, such as disposing an untrusted plugin's session) indefinitely.
/// </summary>
public sealed class RpcPeerInboundDrainTimeoutTests
{
    [Fact]
    public async Task A_finite_drain_timeout_raises_Disconnected_while_a_handler_ignores_cancellation()
    {
        var serializer = NewSerializer();
        await using var connection = new ScriptedConnection();
        var dispatcher = new StuckDispatcher();
        var disconnected = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var peer = RpcPeer
            .Over(connection, serializer, new RpcPeerOptions { InboundDrainTimeout = TimeSpan.FromMilliseconds(200) })
            .Provide((IServiceDispatcher)dispatcher)
            .Start();
        peer.Disconnected += (_, _) => disconnected.TrySetResult(true);

        connection.Enqueue(CreateRequestFrame(serializer, 1, StuckDispatcher.Service, "Hold"));
        await dispatcher.Entered.WaitAsync(Timeout5s);
        connection.Enqueue(Payload.Empty);

        await disconnected.Task.WaitAsync(Timeout10s);
        Assert.True(dispatcher.CancellationObserved, "The stuck handler's token should still be cancelled.");
        Assert.False(dispatcher.Completed);

        // The abandoned handler finishing late must not fault the peer or escape as an unobserved error.
        dispatcher.Release();
        await dispatcher.Finished.WaitAsync(Timeout5s);
        await peer.DisposeAsync().AsTask().WaitAsync(Timeout5s);
    }

    [Fact]
    public async Task The_default_drain_still_waits_for_in_flight_handlers()
    {
        var serializer = NewSerializer();
        await using var connection = new ScriptedConnection();
        var dispatcher = new StuckDispatcher();
        var disconnected = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var peer = RpcPeer
            .Over(connection, serializer, new RpcPeerOptions())
            .Provide((IServiceDispatcher)dispatcher)
            .Start();
        peer.Disconnected += (_, _) => disconnected.TrySetResult(dispatcher.Completed);

        connection.Enqueue(CreateRequestFrame(serializer, 1, StuckDispatcher.Service, "Hold"));
        await dispatcher.Entered.WaitAsync(Timeout5s);
        connection.Enqueue(Payload.Empty);

        await Task.Delay(TimeSpan.FromMilliseconds(300));
        Assert.False(disconnected.Task.IsCompleted);
        dispatcher.Release();
        Assert.True(await disconnected.Task.WaitAsync(Timeout10s));
    }

    [Fact]
    public void The_drain_timeout_rejects_non_positive_values()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new RpcPeerOptions { InboundDrainTimeout = TimeSpan.Zero });
        Assert.Equal(Timeout.InfiniteTimeSpan, new RpcPeerOptions().InboundDrainTimeout);
    }

    private sealed class StuckDispatcher : IServiceDispatcher
    {
        public const string Service = "DrainStuck";

        private readonly TaskCompletionSource<bool> _entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource<bool> _release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource<bool> _finished = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private volatile bool _cancellationObserved;
        private volatile bool _completed;

        public string ServiceName => Service;

        public Task Entered => _entered.Task;

        public Task Finished => _finished.Task;

        public bool CancellationObserved => _cancellationObserved;

        public bool Completed => _completed;

        public async Task DispatchAsync(
            string method,
            ReadOnlyMemory<byte> payload,
            ISerializer serializer,
            IInstanceRegistry registry,
            IBufferWriter<byte> output,
            CancellationToken ct = default)
        {
            using var registration = ct.Register(() => _cancellationObserved = true);
            _entered.TrySetResult(true);
            try
            {
                // Deliberately ignores ct, like a host handler stuck in non-cancellable work.
                await _release.Task.ConfigureAwait(false);
                _completed = true;
            }
            finally
            {
                _finished.TrySetResult(true);
            }
        }

        public void Release() => _release.TrySetResult(true);
    }
}
