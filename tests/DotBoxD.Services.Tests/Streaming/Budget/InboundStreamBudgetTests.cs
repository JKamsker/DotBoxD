using DotBoxD.Services.Protocol;
using DotBoxD.Services.Streaming.Core;
using DotBoxD.Services.Streaming.Remote;
using Xunit;
using static DotBoxD.Services.Tests.Streaming.Budget.CreditRecordingStreams;

namespace DotBoxD.Services.Tests.Streaming.Budget;

/// <summary>
/// <see cref="DotBoxD.Services.Peer.RpcPeerOptions.MaxInboundStreamBufferedBytes"/>: credit is chunk-counted and irrevocable, so the
/// bound reserves one maximum-size frame per granted credit and withholds credit (backpressure) rather than dropping
/// data. These pin the accounting at the stream-manager level, where every reservation is observable.
/// </summary>
public sealed class InboundStreamBudgetTests
{
    private const long MaxFrame = MessageFramer.MaxMessageSize;
    private const int Small = 1024;
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    [Fact]
    public void Without_a_bound_registration_grants_the_full_window_immediately()
    {
        var streams = new CreditRecordingStreams(maxBufferedBytes: null);

        streams.RegisterRequestStream(1);

        Assert.Equal(RpcStreamManager.WindowSize, streams.Credits(1));
        Assert.Equal(0, streams.Reserved);
    }

    [Fact]
    public void With_a_bound_a_request_stream_gets_no_credit_until_its_handler_claims_it()
    {
        var streams = new CreditRecordingStreams(maxBufferedBytes: 4 * MaxFrame);
        var handle = Binary(1);
        streams.Manager.RegisterInbound(new[] { handle }, CancellationToken.None);

        Assert.Equal(0, streams.Credits(1));
        Assert.Equal(0, streams.Reserved);

        var context = new RpcStreamingContext(streams.Manager, Serializer, CancellationToken.None, new[] { handle });
        using var stream = context.GetStream(handle);

        Assert.Equal(RpcStreamManager.WindowSize, streams.Credits(1));
        Assert.Equal(RpcStreamManager.WindowSize * MaxFrame, streams.Reserved);
        streams.Manager.RemoveInbound(1);
        Assert.Equal(0, streams.Reserved);
    }

    [Fact]
    public void A_response_stream_is_credited_at_registration_but_only_within_the_bound()
    {
        var streams = new CreditRecordingStreams(maxBufferedBytes: 2 * MaxFrame);

        streams.Manager.RegisterInboundResponse(Binary(1), CancellationToken.None);

        Assert.Equal(2, streams.Credits(1));
        Assert.Equal(2 * MaxFrame, streams.Reserved);
    }

    [Fact]
    public void Data_sent_to_an_unclaimed_stream_is_dropped_and_counted_as_a_violation()
    {
        var streams = new CreditRecordingStreams(maxBufferedBytes: 4 * MaxFrame);
        streams.RegisterRequestStream(1);

        Assert.True(streams.Deliver(1, Small, out var violation));

        Assert.Equal(RpcStreamManager.StreamCreditExceededMessage, violation);
        Assert.Equal(0, streams.Manager.InboundReceiverCount);
        Assert.Equal(0, streams.Reserved);
    }

    [Fact]
    public void Data_beyond_the_granted_credit_is_dropped_and_the_buffered_chunks_released()
    {
        var streams = new CreditRecordingStreams(maxBufferedBytes: 2 * MaxFrame);
        streams.RegisterRequestStream(1);
        streams.Claim(1);
        Assert.Equal(2, streams.Credits(1));

        // Small arrived chunks free room, so credit is topped up until the unread window is full.
        var delivered = 0;
        while (delivered < streams.Credits(1))
        {
            Assert.True(streams.Deliver(1, Small, out var violation));
            Assert.Null(violation);
            delivered++;
        }

        Assert.Equal(RpcStreamManager.WindowSize, delivered);
        Assert.Equal(RpcStreamManager.WindowSize * Small, streams.Reserved);

        Assert.True(streams.Deliver(1, Small, out var exceeded));

        Assert.Equal(RpcStreamManager.StreamCreditExceededMessage, exceeded);
        Assert.Equal(0, streams.Manager.InboundReceiverCount);
        Assert.Equal(0, streams.Reserved);
    }

    [Fact]
    public void Consuming_a_chunk_releases_its_bytes_and_returns_its_credit()
    {
        var streams = new CreditRecordingStreams(maxBufferedBytes: 4 * MaxFrame);
        streams.RegisterRequestStream(1);
        var receiver = streams.Claim(1);
        Assert.True(streams.Deliver(1, 64 * 1024));
        Assert.Equal(3 * MaxFrame + 64 * 1024, streams.Reserved);

        Assert.Equal(64 * 1024 - MessageFramer.HeaderSize, ConsumeOne(receiver));

        Assert.Equal(RpcStreamManager.WindowSize + 1, streams.Credits(1));
        Assert.Equal(4 * MaxFrame, streams.Reserved);
    }

    [Fact]
    public void Releasing_a_stream_returns_its_unused_credit_and_buffered_bytes()
    {
        var streams = new CreditRecordingStreams(maxBufferedBytes: 4 * MaxFrame);
        streams.RegisterRequestStream(1);
        streams.Claim(1);
        Assert.True(streams.Deliver(1, Small));
        Assert.True(streams.Deliver(1, Small));

        streams.Manager.RemoveInbound(1);

        Assert.Equal(0, streams.Reserved);
    }

    [Fact]
    public void Over_the_bound_credit_is_withheld_and_streams_without_credit_are_served_first()
    {
        var streams = new CreditRecordingStreams(maxBufferedBytes: 2 * MaxFrame);
        streams.RegisterRequestStream(1);
        streams.RegisterRequestStream(2);
        streams.RegisterRequestStream(3);
        var first = streams.Claim(1);
        streams.Claim(2);
        streams.Claim(3);

        // Stream 1 claimed alone and took the whole bound; the others wait instead of being over-granted.
        Assert.Equal((2, 0, 0), (streams.Credits(1), streams.Credits(2), streams.Credits(3)));
        Assert.Equal(2 * MaxFrame, streams.Reserved);

        // An arrived chunk still holds its bytes, so there is no room for another maximum-size frame yet.
        Assert.True(streams.Deliver(1, Small));
        Assert.Equal((2, 0, 0), (streams.Credits(1), streams.Credits(2), streams.Credits(3)));

        // Consuming it frees room for one credit: stream 2 (holding none) goes ahead of stream 1 asking for more.
        ConsumeOne(first);
        Assert.Equal((2, 1, 0), (streams.Credits(1), streams.Credits(2), streams.Credits(3)));

        Assert.True(streams.Deliver(1, Small));
        ConsumeOne(first);
        Assert.Equal((2, 1, 1), (streams.Credits(1), streams.Credits(2), streams.Credits(3)));
        Assert.Equal(2 * MaxFrame, streams.Reserved);
    }

    [Fact]
    public async Task A_waiting_reader_gets_credit_even_when_no_read_ahead_fits_the_bound()
    {
        var streams = new CreditRecordingStreams(maxBufferedBytes: Small);
        streams.RegisterRequestStream(1);
        streams.RegisterRequestStream(2);
        var first = streams.Claim(1);
        var second = streams.Claim(2);
        Assert.Equal((0, 0), (streams.Credits(1), streams.Credits(2)));

        var firstRead = first.ReadChunkAsync(CancellationToken.None);
        var secondRead = second.ReadChunkAsync(CancellationToken.None);

        // One frame of overdraft at a time: the second reader waits until the reservation is back under the bound.
        Assert.Equal((1, 0), (streams.Credits(1), streams.Credits(2)));
        Assert.Equal(MaxFrame, streams.Reserved);

        Assert.True(streams.Deliver(1, Small / 2));
        Assert.Equal((1, 1), (streams.Credits(1), streams.Credits(2)));
        Assert.InRange(streams.Reserved, 0, Small + MaxFrame);

        (await firstRead.AsTask().WaitAsync(Timeout))!.Dispose();
        Assert.Equal(MaxFrame, streams.Reserved);
        Assert.False(secondRead.IsCompleted);
        streams.Manager.Stop();
    }

    [Fact]
    public async Task A_reader_keeps_progressing_while_unread_data_of_a_later_stream_fills_the_bound()
    {
        const int Unread = 12 * 1024 * 1024;
        var streams = new CreditRecordingStreams(maxBufferedBytes: MaxFrame);
        streams.RegisterRequestStream(1);
        streams.RegisterRequestStream(2);

        // The stream the handler reads later is claimed first and fills the bound with data nobody reads yet.
        var later = streams.Claim(2);
        Assert.True(streams.Deliver(2, Unread));
        Assert.Equal(Unread, streams.Reserved);

        var current = streams.Claim(1);
        for (var chunk = 0; chunk < 3; chunk++)
        {
            var read = current.ReadChunkAsync(CancellationToken.None);
            Assert.Equal(chunk + 1, streams.Credits(1));
            Assert.InRange(streams.Reserved, 0, MaxFrame + MaxFrame);

            Assert.True(streams.Deliver(1, 64 * 1024));
            (await read.AsTask().WaitAsync(Timeout))!.Dispose();
        }

        Assert.True(streams.Manager.TryCompleteInbound(1));
        Assert.Null(await current.ReadChunkAsync(CancellationToken.None).AsTask().WaitAsync(Timeout));
        Assert.Equal(Unread - MessageFramer.HeaderSize, ConsumeOne(later));
    }

    [Fact]
    public void A_waiting_reader_with_credit_in_flight_gets_no_extra_credit()
    {
        var streams = new CreditRecordingStreams(maxBufferedBytes: 64 * MaxFrame);
        streams.RegisterRequestStream(1);
        var receiver = streams.Claim(1);
        Assert.Equal(RpcStreamManager.WindowSize, streams.Credits(1));

        var read = receiver.ReadChunkAsync(CancellationToken.None);

        Assert.False(read.IsCompleted);
        Assert.Equal(RpcStreamManager.WindowSize, streams.Credits(1));
        streams.Manager.Stop();
    }

    [Fact]
    public void Stopping_the_manager_releases_every_reservation()
    {
        var streams = new CreditRecordingStreams(maxBufferedBytes: 8 * MaxFrame);
        streams.RegisterRequestStream(1);
        streams.Manager.RegisterInboundResponse(Binary(2), CancellationToken.None);
        streams.Claim(1);
        Assert.True(streams.Deliver(2, Small));

        streams.Manager.Stop();

        Assert.Equal(0, streams.Reserved);
    }
}
