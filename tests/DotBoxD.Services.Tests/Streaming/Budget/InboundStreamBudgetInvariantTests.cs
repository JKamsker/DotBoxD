using DotBoxD.Services.Protocol;
using DotBoxD.Services.Streaming.Core;
using Xunit;

namespace DotBoxD.Services.Tests.Streaming.Budget;

/// <summary>
/// Drives random claim / deliver / consume / wait-for-data / release sequences from a sender that honors credit,
/// and checks after every step that the peer's reservation equals an independent model (unused credit × maximum
/// frame + buffered frame bytes) and never exceeds the hard ceiling: the bound plus one frame per open stream, the
/// most waiting readers can be granted beyond it.
/// </summary>
public sealed class InboundStreamBudgetInvariantTests
{
    private const long MaxFrame = MessageFramer.MaxMessageSize;
    private const int StreamCount = 5;
    private const int Steps = 3000;
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);
    private static readonly int[] FrameSizes = { MessageFramer.HeaderSize + 1, 4096, 64 * 1024, 1024 * 1024 };

    [Theory]
    [InlineData(1, 3L)]
    [InlineData(2, 1L)]
    [InlineData(3, 7L)]
    [InlineData(4, 20L)]
    public async Task Reservation_matches_the_model_and_never_exceeds_the_bound(int seed, long limitFrames)
    {
        var limit = limitFrames * MaxFrame;
        var streams = new CreditRecordingStreams(limit, maxInboundStreamsPerPeer: StreamCount);
        var random = new Random(seed);
        var model = new StreamModel[StreamCount + 1];
        for (var id = 1; id <= StreamCount; id++)
        {
            model[id] = StreamModel.Register(streams, id);
        }

        var deliveries = 0;
        var consumed = 0;
        var waits = 0;
        for (var step = 0; step < Steps; step++)
        {
            var id = random.Next(1, StreamCount + 1);
            var stream = model[id];
            switch (random.Next(11))
            {
                case 0 when stream.Receiver is null:
                    stream.Receiver = streams.Claim(id);
                    break;
                case 1 or 2 or 3 or 4 when stream.Unused(streams) > 0:
                    var size = FrameSizes[random.Next(FrameSizes.Length)];
                    Assert.True(streams.Deliver(id, size, out var violation));
                    Assert.Null(violation);
                    stream.Delivered++;
                    deliveries++;
                    if (stream.PendingRead is { } read)
                    {
                        // A waiting reader takes the chunk straight away.
                        (await read.WaitAsync(Timeout))!.Dispose();
                        stream.PendingRead = null;
                        consumed++;
                    }
                    else
                    {
                        stream.Buffered.Enqueue(size);
                    }

                    break;
                case 5 or 6 or 7 when stream.Buffered.Count > 0:
                    CreditRecordingStreams.ConsumeOne(stream.Receiver!);
                    stream.Buffered.Dequeue();
                    consumed++;
                    break;
                case 8 when random.Next(4) == 0:
                    streams.Manager.RemoveInbound(id);
                    await ObserveAbortedReadAsync(stream);
                    model[id] = StreamModel.Register(streams, id);
                    break;
                case 9 or 10 when stream.Receiver is not null && stream.Buffered.Count == 0 && stream.PendingRead is null:
                    stream.PendingRead = stream.Receiver.ReadChunkAsync(CancellationToken.None).AsTask();
                    Assert.False(stream.PendingRead.IsCompleted);
                    waits++;
                    break;
            }

            var expected = 0L;
            for (var other = 1; other <= StreamCount; other++)
            {
                expected += model[other].ReservedBytes(streams);
                Assert.InRange(model[other].Unused(streams) + model[other].Buffered.Count, 0, RpcStreamManager.WindowSize);
            }

            Assert.Equal(expected, streams.Reserved);
            Assert.InRange(streams.Reserved, 0, limit + (StreamCount * MaxFrame));
        }

        // Guard against a vacuous run: data must actually have flowed through the bound.
        Assert.InRange(deliveries, 50, Steps);
        Assert.InRange(consumed, 25, Steps);
        Assert.InRange(waits, 25, Steps);
        for (var id = 1; id <= StreamCount; id++)
        {
            streams.Manager.RemoveInbound(id);
            await ObserveAbortedReadAsync(model[id]);
        }

        Assert.Equal(0, streams.Reserved);
    }

    private static async Task ObserveAbortedReadAsync(StreamModel stream)
    {
        if (stream.PendingRead is not { } read)
        {
            return;
        }

        try
        {
            (await read.WaitAsync(Timeout))?.Dispose();
        }
        catch (Exception ex) when (ex is not TimeoutException)
        {
            // The released stream failed its waiting reader, as intended.
        }
    }

    private sealed class StreamModel(int streamId, int creditBase)
    {
        public RpcStreamReceiver? Receiver { get; set; }

        public Task<DotBoxD.Services.Streaming.Frames.RpcStreamChunk?>? PendingRead { get; set; }

        public int Delivered { get; set; }

        public Queue<int> Buffered { get; } = new();

        // Credit recorded before this registration belongs to the stream id's previous (released) incarnation.
        public static StreamModel Register(CreditRecordingStreams streams, int id)
        {
            streams.RegisterRequestStream(id);
            return new StreamModel(id, streams.Credits(id));
        }

        public int Unused(CreditRecordingStreams streams) => streams.Credits(streamId) - creditBase - Delivered;

        public long ReservedBytes(CreditRecordingStreams streams) =>
            (Unused(streams) * MaxFrame) + Buffered.Sum(size => (long)size);
    }
}
