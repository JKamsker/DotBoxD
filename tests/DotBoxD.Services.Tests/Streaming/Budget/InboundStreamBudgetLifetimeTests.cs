using DotBoxD.Services.Protocol;
using DotBoxD.Services.Streaming.Core;
using DotBoxD.Services.Streaming.Frames;
using DotBoxD.Services.Streaming.Remote;
using Xunit;
using static DotBoxD.Services.Tests.Streaming.Budget.CreditRecordingStreams;

namespace DotBoxD.Services.Tests.Streaming.Budget;

/// <summary>
/// The stream byte budget must come back when a request ends even if its handler abandoned a reader holding a chunk,
/// and idle streams must not starve a stream that is being read — while the reservation stays under the documented
/// hard ceiling (the bound plus one maximum-size frame per stream the peer may have open).
/// </summary>
public sealed class InboundStreamBudgetLifetimeTests
{
    private const long MaxFrame = MessageFramer.MaxMessageSize;
    private const long PluginBound = 64L * 1024 * 1024;
    private const int PluginStreamsPerPeer = 16;
    private const int Small = 1024;
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    [Fact]
    public async Task Ending_a_request_returns_a_chunk_its_reader_still_holds_and_a_late_dispose_releases_nothing()
    {
        var streams = new CreditRecordingStreams(maxBufferedBytes: Small);
        streams.RegisterRequestStream(1);
        var receiver = streams.Claim(1);
        var read = receiver.ReadChunkAsync(CancellationToken.None);
        Assert.True(streams.Deliver(1, Small));
        var held = (await read.AsTask().WaitAsync(Timeout))!;
        Assert.Equal(Small, streams.Reserved);

        streams.Manager.RemoveInbound(1);

        Assert.Equal(0, streams.Reserved);
        held.Dispose();
        Assert.Equal(0, streams.Reserved);
    }

    [Fact]
    public async Task Retiring_a_request_covers_a_stream_aborted_earlier_while_its_reader_held_a_chunk()
    {
        var streams = new CreditRecordingStreams(maxBufferedBytes: Small);
        var receivers = streams.Manager.RegisterInbound([Binary(1)], CancellationToken.None)!;
        var request = new RpcRequestInboundStreams(streams.Manager, receivers);
        var receiver = streams.Claim(1);
        var read = receiver.ReadChunkAsync(CancellationToken.None);
        Assert.True(streams.Deliver(1, Small));
        var held = (await read.AsTask().WaitAsync(Timeout))!;

        // Data beyond the granted credit aborts and unregisters the stream, but the handler still holds its chunk.
        Assert.True(streams.Deliver(1, Small, out var violation));
        Assert.Equal(RpcStreamManager.StreamCreditExceededMessage, violation);
        Assert.Equal(Small, streams.Reserved);

        request.Retire();

        Assert.Equal(0, streams.Reserved);
        held.Dispose();
        Assert.Equal(0, streams.Reserved);
    }

    [Fact]
    public async Task Ending_a_request_returns_what_a_parked_pipe_pump_and_a_partly_read_stream_hold()
    {
        var streams = new CreditRecordingStreams(maxBufferedBytes: 8 * MaxFrame);
        RpcStreamHandle[] handles = [Binary(1), Binary(2)];
        var request = new RpcRequestInboundStreams(
            streams.Manager,
            streams.Manager.RegisterInbound(handles, CancellationToken.None)!);
        var context = new RpcStreamingContext(streams.Manager, Serializer, CancellationToken.None, handles, request);
        var pipe = context.GetPipe(handles[0]);
        var stream = context.GetStream(handles[1]);

        // Over the pipe's pause threshold, and the handler reads once without advancing: the pump parks in
        // FlushAsync holding its chunk.
        Assert.True(streams.Deliver(1, 256 * 1024));
        var peeked = await pipe.Reader.ReadAsync().AsTask().WaitAsync(Timeout);
        Assert.True(streams.Deliver(2, Small));
        Assert.Equal(4, await stream.ReadAsync(new byte[4]).AsTask().WaitAsync(Timeout));
        Assert.True(streams.Reserved > 0);

        request.Retire();

        Assert.Equal(0, streams.Reserved);
        await RequestEndReaderTests.AssertPipeFaultsAsync(pipe.Reader, peeked);
        await stream.ReadExactlyAsync(new byte[Small - MessageFramer.HeaderSize - 4]).AsTask().WaitAsync(Timeout);
        await Assert.ThrowsAsync<DotBoxD.Services.Exceptions.ServiceConnectionException>(() => stream.ReadAsync(new byte[4]).AsTask());
        stream.Dispose();
        Assert.Equal(0, streams.Reserved);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Ending_a_request_tombstones_its_open_streams_quietly_only_for_data_they_had_credit_for(bool claimed)
    {
        var streams = new CreditRecordingStreams(maxBufferedBytes: 4 * MaxFrame);
        var request = new RpcRequestInboundStreams(
            streams.Manager,
            streams.Manager.RegisterInbound([Binary(1)], CancellationToken.None)!);
        if (claimed)
        {
            streams.Claim(1);
        }

        request.Retire();

        Assert.Equal(1, streams.Manager.CanceledInboundCount);
        Assert.True(streams.Deliver(1, Small, out var violation));
        Assert.Equal(claimed ? null : RpcStreamManager.StreamCreditExceededMessage, violation);
        Assert.True(streams.Manager.TryCompleteInbound(1));
        Assert.Equal(0, streams.Manager.CanceledInboundCount);
        Assert.Equal(0, streams.Reserved);
    }

    [Fact]
    public void Retiring_a_request_never_ends_a_later_stream_that_reused_its_id()
    {
        var streams = new CreditRecordingStreams(maxBufferedBytes: 4 * MaxFrame);
        var receivers = streams.Manager.RegisterInbound([Binary(1)], CancellationToken.None)!;
        var request = new RpcRequestInboundStreams(streams.Manager, receivers);
        Assert.True(streams.Manager.TryCompleteInbound(1));
        streams.Manager.RemoveCompletedInbound(receivers[0]);
        var later = streams.RegisterRequestStream(1);

        request.Retire();

        Assert.False(later.IsCompleted);
        Assert.Same(later, streams.Manager.GetRegisteredInbound(Binary(1)));
        streams.Manager.Stop();
    }

    [Fact]
    public async Task Idle_streams_cannot_starve_a_stream_that_is_being_read_under_the_plugin_profile()
    {
        var streams = new CreditRecordingStreams(PluginBound, PluginStreamsPerPeer);
        for (var id = 1; id <= 3; id++)
        {
            streams.RegisterRequestStream(id);
        }

        // Stream 1 takes every read-ahead credit and stream 2's reader its one demand frame; neither sender sends.
        streams.Claim(1);
        var idleRead = streams.Claim(2).ReadChunkAsync(CancellationToken.None);
        Assert.Equal((RpcStreamManager.WindowSize, 1), (streams.Credits(1), streams.Credits(2)));

        var active = streams.Claim(3);
        for (var chunk = 1; chunk <= 3; chunk++)
        {
            var read = active.ReadChunkAsync(CancellationToken.None);
            Assert.Equal(chunk, streams.Credits(3));
            Assert.True(streams.Deliver(3, 64 * 1024));
            (await read.AsTask().WaitAsync(Timeout))!.Dispose();
        }

        Assert.True(streams.Manager.TryCompleteInbound(3));
        Assert.Null(await active.ReadChunkAsync(CancellationToken.None).AsTask().WaitAsync(Timeout));
        Assert.False(idleRead.IsCompleted);
        Assert.InRange(streams.Reserved, 0, PluginBound + (PluginStreamsPerPeer * MaxFrame));
        streams.Manager.Stop();
    }

    [Fact]
    public async Task Demand_stops_at_the_hard_ceiling_until_a_held_chunk_is_released()
    {
        var streams = new CreditRecordingStreams(maxBufferedBytes: Small, maxInboundStreamsPerPeer: 2);
        var ceiling = Small + (2 * MaxFrame);

        // A completed stream no longer counts as open, but the full-size chunk its reader holds is still reserved.
        streams.RegisterRequestStream(1);
        var first = streams.Claim(1);
        var firstRead = first.ReadChunkAsync(CancellationToken.None);
        Assert.True(streams.Deliver(1, (int)MaxFrame));
        RpcStreamChunk held = (await firstRead.AsTask().WaitAsync(Timeout))!;
        Assert.True(streams.Manager.TryCompleteInbound(1));

        streams.RegisterRequestStream(2);
        _ = streams.Claim(2).ReadChunkAsync(CancellationToken.None);
        Assert.Equal(1, streams.Credits(2));
        Assert.Equal(2 * MaxFrame, streams.Reserved);

        streams.RegisterRequestStream(3);
        var third = streams.Claim(3).ReadChunkAsync(CancellationToken.None);
        Assert.Equal(0, streams.Credits(3));
        Assert.InRange(streams.Reserved, 0, ceiling);

        held.Dispose();
        Assert.Equal(1, streams.Credits(3));
        Assert.InRange(streams.Reserved, 0, ceiling);
        Assert.False(third.IsCompleted);
        streams.Manager.Stop();
    }
}
