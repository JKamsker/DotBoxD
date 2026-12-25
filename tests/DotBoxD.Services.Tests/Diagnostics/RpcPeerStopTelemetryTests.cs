using System.Diagnostics.Metrics;
using DotBoxD.Codecs.MessagePack;
using DotBoxD.Services.Diagnostics;
using DotBoxD.Services.Peer;
using DotBoxD.Services.Transport;
using Xunit;

namespace DotBoxD.Services.Tests.Diagnostics;

[Collection(RpcTelemetryCollection.Name)]
public sealed class RpcPeerStopTelemetryTests
{
    [Theory]
    [InlineData(nameof(RpcPeer.ReadError))]
    [InlineData(nameof(RpcPeer.Disconnected))]
    public async Task A_peer_disposed_by_its_own_event_handler_is_no_longer_active(string eventName)
    {
        long active = 0;
        long started = 0;
        using var listener = new MeterListener();
        listener.InstrumentPublished = (instrument, current) =>
        {
            if (instrument.Meter.Name == RpcTelemetry.InstrumentationName &&
                instrument.Name == "dotboxd.rpc.peers.active")
            {
                current.EnableMeasurementEvents(instrument);
            }
        };
        listener.SetMeasurementEventCallback<long>((_, measurement, _, _) =>
        {
            Interlocked.Add(ref active, measurement);
            Interlocked.Add(ref started, Math.Max(0, measurement));
        });
        listener.Start();
        var invalidFrame = new MemoryStream(Enumerable.Repeat((byte)0xFF, 32).ToArray());
        var peer = RpcPeer.Over(new StreamConnection(invalidFrame), new MessagePackRpcSerializer());
        var disposed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        async void Dispose()
        {
            await peer.DisposeAsync();
            disposed.SetResult();
        }

        if (eventName == nameof(RpcPeer.ReadError))
        {
            peer.ReadError += (_, _) => Dispose();
        }
        else
        {
            peer.Disconnected += (_, _) => Dispose();
        }

        peer.Start();
        await disposed.Task.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Equal(1, Interlocked.Read(ref started));
        Assert.Equal(0, Interlocked.Read(ref active));
    }
}
