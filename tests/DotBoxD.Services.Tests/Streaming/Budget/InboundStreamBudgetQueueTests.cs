using DotBoxD.Services.Protocol;
using DotBoxD.Services.Streaming.Budget;
using DotBoxD.Services.Streaming.Core;
using DotBoxD.Services.Streaming.Remote;
using Xunit;
using static DotBoxD.Services.Tests.Streaming.Budget.CreditRecordingStreams;

namespace DotBoxD.Services.Tests.Streaming.Budget;

/// <summary>
/// The budget's credit queues must forget a stream once it is released. Read-ahead queues drain only while
/// read-ahead fits under the bound, so if a remote holds read-ahead credit it never uses, every later stream would
/// otherwise stay queued (with its receiver) for the life of the connection.
/// </summary>
public sealed class InboundStreamBudgetQueueTests
{
    private const long MaxFrame = MessageFramer.MaxMessageSize;
    private const long PluginBound = 64L * 1024 * 1024;
    private const int PluginStreamsPerPeer = 16;
    private const int Requests = 5000;
    private const int Small = 1024;

    [Fact]
    public async Task Short_streamed_requests_leave_no_queued_accounts_while_read_ahead_is_exhausted()
    {
        var streams = new CreditRecordingStreams(PluginBound, PluginStreamsPerPeer);

        // A claimed stream whose sender takes all read-ahead (4 x 16 MiB = the bound) and never sends.
        streams.RegisterRequestStream(1);
        streams.Claim(1);
        Assert.Equal(RpcStreamManager.WindowSize, streams.Credits(1));

        for (var id = 2; id < Requests + 2; id++)
        {
            var request = new RpcRequestInboundStreams(
                streams.Manager,
                streams.Manager.RegisterInbound([Binary(id)], CancellationToken.None)!);
            var receiver = streams.Claim(id);

            // Read-ahead is exhausted, so the stream is served one demand frame at a time.
            var read = receiver.ReadChunkAsync(CancellationToken.None);
            Assert.Equal(1, streams.Credits(id));
            Assert.True(streams.Deliver(id, Small));
            (await read)!.Dispose();
            Assert.True(streams.Manager.TryCompleteInbound(id));
            Assert.Null(await receiver.ReadChunkAsync(CancellationToken.None));
            request.Retire();

            Assert.InRange(streams.Manager.InboundStreamQueuedAccountCount, 0, 1);
        }

        Assert.Equal(RpcStreamManager.WindowSize * MaxFrame, streams.Reserved);
        Assert.Equal(0, streams.Manager.CanceledInboundCount);
        streams.Manager.Stop();
        Assert.Equal(0, streams.Manager.InboundStreamQueuedAccountCount);
        Assert.Equal(0, streams.Reserved);
    }

    [Fact]
    public async Task Streams_aborted_while_waiting_for_demand_credit_leave_every_queue()
    {
        var streams = new CreditRecordingStreams(maxBufferedBytes: Small, maxInboundStreamsPerPeer: 2);

        // A completed stream's reader holds a full-size chunk and a second reader holds the last demand frame, so
        // further readers wait at the hard ceiling: queued for demand and for read-ahead.
        streams.RegisterRequestStream(1);
        var first = streams.Claim(1);
        var firstRead = first.ReadChunkAsync(CancellationToken.None);
        Assert.True(streams.Deliver(1, (int)MaxFrame));
        using var held = (await firstRead)!;
        Assert.True(streams.Manager.TryCompleteInbound(1));
        streams.RegisterRequestStream(2);
        _ = streams.Claim(2).ReadChunkAsync(CancellationToken.None);
        Assert.Equal(1, streams.Credits(2));

        for (var id = 3; id < Requests + 3; id++)
        {
            streams.RegisterRequestStream(id);
            var waiting = streams.Claim(id).ReadChunkAsync(CancellationToken.None);
            Assert.Equal(0, streams.Credits(id));
            streams.Manager.RemoveInbound(id);
            await Assert.ThrowsAnyAsync<Exception>(() => waiting.AsTask());

            // Only stream 2 still wants read-ahead.
            Assert.Equal(1, streams.Manager.InboundStreamQueuedAccountCount);
        }

        streams.Manager.Stop();
        Assert.Equal(0, streams.Manager.InboundStreamQueuedAccountCount);
    }

    [Theory]
    [InlineData(long.MaxValue)]
    [InlineData(long.MaxValue - 1)]
    [InlineData(long.MaxValue - MaxFrame)]
    public void The_hard_ceiling_saturates_instead_of_overflowing(long bound)
    {
        Assert.Equal(long.MaxValue, RpcInboundStreamBudget.CeilingFor(bound, PluginStreamsPerPeer));
        Assert.Equal(PluginBound + (PluginStreamsPerPeer * MaxFrame), RpcInboundStreamBudget.CeilingFor(PluginBound, PluginStreamsPerPeer));
    }
}
