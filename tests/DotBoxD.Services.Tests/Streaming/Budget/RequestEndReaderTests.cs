using System.IO.Pipelines;
using DotBoxD.Services.Exceptions;
using DotBoxD.Services.Protocol;
using DotBoxD.Services.Streaming.Remote;
using Xunit;
using static DotBoxD.Services.Tests.Streaming.Budget.CreditRecordingStreams;

namespace DotBoxD.Services.Tests.Streaming.Budget;

/// <summary>
/// A handler may hand a stream argument to work that outlives its call. Ending the request must make such a reader
/// fail safely: a <see cref="Stream"/> keeps the chunk it is reading (ending the request must not free memory a read
/// may be copying from), and a pipe whose pump was parked must report the cut, not a clean end of truncated data.
/// </summary>
public sealed class RequestEndReaderTests
{
    private const long MaxFrame = MessageFramer.MaxMessageSize;
    private const int PayloadBytes = 4096;
    private const int Iterations = 50;
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    [Fact]
    public async Task A_stream_read_outliving_its_request_sees_only_its_own_bytes_then_an_error()
    {
        var streams = new CreditRecordingStreams(maxBufferedBytes: 8 * MaxFrame);
        for (var id = 1; id <= Iterations; id++)
        {
            var (request, context) = StartRequest(streams, id);
            var stream = context.GetStream(Binary(id));
            Assert.True(DeliverPattern(streams, id, (byte)id));
            Assert.Equal(1, await stream.ReadAsync(new byte[1]).AsTask().WaitAsync(Timeout));

            var background = Task.Run(() => ReadUntilEndedAsync(stream, (byte)id));
            request.Retire();

            // Frames for other streams reuse pooled buffers; a freed chunk would show their bytes.
            var other = Iterations + id;
            var (otherRequest, otherContext) = StartRequest(streams, other);
            using (var otherStream = otherContext.GetStream(Binary(other)))
            {
                Assert.True(DeliverPattern(streams, other, 0xEE));
                await otherStream.ReadExactlyAsync(new byte[PayloadBytes]).AsTask().WaitAsync(Timeout);
            }

            otherRequest.Retire();
            Assert.Equal(PayloadBytes, await background.WaitAsync(Timeout));
            stream.Dispose();
        }

        Assert.Equal(0, streams.Reserved);
    }

    [Fact]
    public async Task A_completed_stream_whose_unread_data_is_dropped_at_request_end_reports_the_cut()
    {
        var streams = new CreditRecordingStreams(maxBufferedBytes: 8 * MaxFrame);
        var (request, context) = StartRequest(streams, 1);
        var stream = context.GetStream(Binary(1));
        Assert.True(DeliverPattern(streams, 1, 0x11));
        Assert.True(DeliverPattern(streams, 1, 0x11));
        Assert.True(streams.Manager.TryCompleteInbound(1)); // the sender finished; both chunks are still buffered
        Assert.Equal(1, await stream.ReadAsync(new byte[1]).AsTask().WaitAsync(Timeout));

        request.Retire();

        // The chunk being read stays readable; the dropped second chunk must surface as an error, not a clean end.
        Assert.Equal(PayloadBytes, await ReadUntilEndedAsync(stream, 0x11).WaitAsync(Timeout));
        stream.Dispose();
        Assert.Equal(0, streams.Reserved);
    }

    [Fact]
    public async Task A_pipe_whose_parked_pump_is_ended_with_its_request_faults_instead_of_ending_cleanly()
    {
        var streams = new CreditRecordingStreams(maxBufferedBytes: 8 * MaxFrame);
        var (request, context) = StartRequest(streams, 1);
        var pipe = context.GetPipe(Binary(1));

        // Over the pipe's pause threshold, so the pump parks in FlushAsync.
        Assert.True(streams.Deliver(1, 256 * 1024));
        var peeked = await pipe.Reader.ReadAsync().AsTask().WaitAsync(Timeout);

        request.Retire();

        await AssertPipeFaultsAsync(pipe.Reader, peeked);
        Assert.Equal(0, streams.Reserved);
    }

    /// <summary>Polls without examining anything (keeping a parked writer parked) until the pipe reports its cut.</summary>
    internal static async Task AssertPipeFaultsAsync(PipeReader reader, ReadResult result)
    {
        using var timeout = new CancellationTokenSource(Timeout);
        while (true)
        {
            Assert.False(result.IsCompleted, "A pipe cut short when its request ended must not end cleanly.");
            reader.AdvanceTo(result.Buffer.Start);
            await Task.Delay(10, timeout.Token);
            try
            {
                result = await reader.ReadAsync(timeout.Token);
            }
            catch (ServiceConnectionException ex)
            {
                Assert.Contains("no longer active", ex.Message, StringComparison.Ordinal);
                return;
            }
        }
    }

    private static (RpcRequestInboundStreams Request, RpcStreamingContext Context) StartRequest(
        CreditRecordingStreams streams,
        int id)
    {
        RpcStreamHandle[] handles = [Binary(id)];
        var request = new RpcRequestInboundStreams(
            streams.Manager,
            streams.Manager.RegisterInbound(handles, CancellationToken.None)!);
        return (request, new RpcStreamingContext(streams.Manager, Serializer, CancellationToken.None, handles, request));
    }

    private static bool DeliverPattern(CreditRecordingStreams streams, int id, byte value)
    {
        var payload = new byte[PayloadBytes];
        Array.Fill(payload, value);
        return streams.Manager.TryAcceptBudgetedItem(
            id,
            MessageFramer.FrameToPayload(id, MessageType.StreamItem, payload),
            out _);
    }

    // Counts the bytes read (one was read before the request ended) until the ended stream fails the read.
    private static async Task<int> ReadUntilEndedAsync(Stream stream, byte expected)
    {
        var total = 1;
        var buffer = new byte[7];
        try
        {
            int read;
            while ((read = await stream.ReadAsync(buffer)) > 0)
            {
                for (var i = 0; i < read; i++)
                {
                    Assert.Equal(expected, buffer[i]);
                }

                total += read;
            }

            Assert.Fail("A stream cut short when its request ended must not end cleanly.");
        }
        catch (ServiceConnectionException)
        {
        }

        return total;
    }
}
