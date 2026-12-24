using DotBoxD.Services.Diagnostics;
using DotBoxD.Services.Peer;
using DotBoxD.Services.Protocol;
using DotBoxD.Services.Streaming.Core;
using DotBoxD.Services.Tests.Support;
using Xunit;

namespace DotBoxD.Services.Tests.Streaming.Admission;

/// <summary>
/// The stream-memory attack end to end against a real peer driven by a raw, possibly hostile remote: a request's
/// streams get no credit while it waits for a dispatch slot, data sent without credit is dropped and counted as a
/// protocol violation, stream declarations the method cannot take count toward the protocol-error limit, and streams
/// declared for an unknown service get the usual not-found error without counting.
/// </summary>
public sealed class InboundStreamAdmissionPeerTests
{
    private const long Bound = 64L * 1024 * 1024;
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan Quiet = TimeSpan.FromMilliseconds(300);

    [Fact]
    public async Task A_queued_requests_streams_get_credit_only_once_its_handler_claims_them()
    {
        var (clientConnection, serverConnection) = InMemoryPipe.CreateConnectionPair();
        await using var client = new RawStreamClient(clientConnection);
        var dispatcher = new HoldingStreamDispatcher();
        await using var server = StartServer(serverConnection, dispatcher, maxProtocolErrorsPerSecond: null);

        await client.SendRequestAsync(1, HoldingStreamDispatcher.Name, "Hold", 0);
        await dispatcher.HoldEntered.Task.WaitAsync(Timeout);
        await client.SendRequestAsync(2, HoldingStreamDispatcher.Name, "Upload", 7, Binary(7));

        // Queued behind the held call (one dispatch slot): its stream must not be able to pin memory yet.
        Assert.Null(await client.WaitForAsync(MessageType.StreamCredit, Quiet));

        dispatcher.Release();
        var credit = await client.WaitForAsync(MessageType.StreamCredit, Timeout);
        Assert.Equal(7, credit?.Id);
        Assert.True(RpcRawFrame.TryReadInt32(credit!.Value.Frame, out var granted));
        Assert.Equal(RpcStreamManager.WindowSize, granted);

        await client.SendChunkAsync(7, 1000);
        await client.SendCompleteAsync(7);
        Assert.Equal(1000, await ReadResultAsync(client, messageId: 2));
    }

    [Fact]
    public async Task Stream_data_sent_without_credit_is_dropped_and_reported_as_a_protocol_violation()
    {
        var (clientConnection, serverConnection) = InMemoryPipe.CreateConnectionPair();
        await using var client = new RawStreamClient(clientConnection);
        var dispatcher = new HoldingStreamDispatcher();
        await using var server = StartServer(serverConnection, dispatcher, maxProtocolErrorsPerSecond: null);
        var violation = ObserveProtocolError(server);

        await client.SendRequestAsync(1, HoldingStreamDispatcher.Name, "Hold", 0);
        await dispatcher.HoldEntered.Task.WaitAsync(Timeout);
        await client.SendRequestAsync(2, HoldingStreamDispatcher.Name, "Upload", 7, Binary(7));
        await client.SendChunkAsync(7, 1024 * 1024);

        Assert.Equal(RpcStreamManager.StreamCreditExceededMessage, await violation.WaitAsync(Timeout));

        // The aborted stream is gone, so the call fails when its handler finally claims it.
        dispatcher.Release();
        var error = await client.WaitForAsync(MessageType.Error, Timeout);
        Assert.Equal(2, error?.Id);
    }

    [Fact]
    public async Task Stream_declarations_the_method_cannot_take_count_toward_the_protocol_error_limit()
    {
        var (clientConnection, serverConnection) = InMemoryPipe.CreateConnectionPair();
        await using var client = new RawStreamClient(clientConnection);
        var dispatcher = new HoldingStreamDispatcher();
        await using var server = StartServer(serverConnection, dispatcher, maxProtocolErrorsPerSecond: 2);
        var disconnected = new TaskCompletionSource<Exception?>(TaskCreationOptions.RunContinuationsAsynchronously);
        server.Disconnected += (_, e) => disconnected.TrySetResult(e.Error);

        var first = ObserveProtocolError(server);
        await client.SendRequestAsync(1, HoldingStreamDispatcher.Name, "Hold", 0, Binary(11));
        Assert.Contains("the method takes 0 and 0", await first.WaitAsync(Timeout), StringComparison.Ordinal);
        Assert.Equal(1, (await client.WaitForAsync(MessageType.Error, Timeout))?.Id);
        Assert.False(dispatcher.HoldEntered.Task.IsCompleted);

        for (var messageId = 2; messageId <= 5 && !disconnected.Task.IsCompleted; messageId++)
        {
            await client.SendRequestAsync(messageId, HoldingStreamDispatcher.Name, "Missing", 0, Binary(10 + messageId));
        }

        Assert.IsType<InvalidDataException>(await disconnected.Task.WaitAsync(Timeout));
    }

    [Fact]
    public async Task Streams_declared_for_an_unknown_service_get_the_not_found_error_and_are_no_violation()
    {
        var (clientConnection, serverConnection) = InMemoryPipe.CreateConnectionPair();
        await using var client = new RawStreamClient(clientConnection);
        await using var server = StartServer(serverConnection, new HoldingStreamDispatcher(), maxProtocolErrorsPerSecond: 1);
        var violation = ObserveProtocolError(server);

        for (var messageId = 1; messageId <= 5; messageId++)
        {
            await client.SendRequestAsync(messageId, "Unknown", "Upload", 0, Binary(10 + messageId));
            var error = await client.WaitForAsync(MessageType.Error, Timeout);
            Assert.Equal(messageId, error?.Id);
            Assert.True(MessageFramer.TryReadFrame(error!.Value.Frame, out _, out _, out var envelope, out _));
            Assert.Equal(RpcErrorTypes.ServiceNotFound, RawStreamClient.Serializer.Deserialize<RpcResponse>(envelope).ErrorType);
        }

        Assert.Null(await client.WaitForAsync(MessageType.StreamCredit, Quiet));
        Assert.False(violation.IsCompleted);

        // Still connected, and stream ids the rejected requests declared are free for a real call.
        await client.SendRequestAsync(6, HoldingStreamDispatcher.Name, "Upload", 11, Binary(11));
        Assert.Equal(11, (await client.WaitForAsync(MessageType.StreamCredit, Timeout))?.Id);
        await client.SendChunkAsync(11, 1000);
        await client.SendCompleteAsync(11);
        Assert.Equal(1000, await ReadResultAsync(client, messageId: 6));
    }

    private static RpcPeer StartServer(
        PipeConnection connection,
        HoldingStreamDispatcher dispatcher,
        int? maxProtocolErrorsPerSecond) =>
        RpcPeer
            .Over(
                connection,
                RawStreamClient.Serializer,
                new RpcPeerOptions
                {
                    RequestTimeout = Timeout,
                    MaxConcurrentInboundDispatch = 1,
                    MaxInboundStreamBufferedBytes = Bound,
                    MaxProtocolErrorsPerSecond = maxProtocolErrorsPerSecond,
                })
            .Provide(dispatcher)
            .Start();

    private static Task<string> ObserveProtocolError(RpcPeer peer)
    {
        var observed = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        peer.ProtocolError += (_, e) => observed.TrySetResult(e.Message);
        return observed.Task;
    }

    private static async Task<int> ReadResultAsync(RawStreamClient client, int messageId)
    {
        while (true)
        {
            var response = await client.WaitForAsync(MessageType.Response, Timeout)
                ?? throw new TimeoutException($"No response to request {messageId}.");
            if (response.Id != messageId)
            {
                continue;
            }

            Assert.True(MessageFramer.TryReadFrame(response.Frame, out _, out _, out _, out var payload));
            return RawStreamClient.Serializer.Deserialize<int>(payload);
        }
    }

    private static RpcStreamHandle Binary(int id) => new(id, RpcStreamKind.Binary);
}
