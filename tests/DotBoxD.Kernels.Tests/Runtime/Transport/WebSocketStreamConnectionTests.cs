using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using DotBoxD.Services.Protocol;
using DotBoxD.Services.Transport;

namespace DotBoxD.Kernels.Tests.Runtime.Transport;

/// <summary>
/// Backs the "WebSocket" documentation page: <see cref="StreamConnection"/> over the .NET 10
/// <see cref="WebSocketStream"/> frames correctly and enforces the message limit before it buffers a body.
/// </summary>
public sealed class WebSocketStreamConnectionTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(15);

    [Fact]
    public async Task Frames_larger_than_a_read_buffer_arrive_intact()
    {
        var (client, server) = await CreatePairAsync();
        await using var sending = Wrap(client);
        await using var receiving = Wrap(server);
        using var small = MessageFramer.FrameToPayload(1, MessageType.Cancel, []);
        var body = new byte[300_000];
        new Random(1).NextBytes(body);
        using var large = MessageFramer.FrameToPayload(2, MessageType.Request, body);

        var send = SendBothAsync();
        using var first = await receiving.ReceiveAsync().WaitAsync(Timeout);
        using var second = await receiving.ReceiveAsync().WaitAsync(Timeout);
        await send.WaitAsync(Timeout);

        Assert.Equal(small.Memory.ToArray(), first.Memory.ToArray());
        Assert.Equal(large.Memory.ToArray(), second.Memory.ToArray());

        async Task SendBothAsync()
        {
            await sending.SendAsync(small.Memory);
            await sending.SendAsync(large.Memory);
        }
    }

    [Fact]
    public async Task Oversized_frame_is_refused_from_its_length_prefix()
    {
        var (client, server) = await CreatePairAsync();
        using var rawClient = client;
        await using var receiving = Wrap(server, maxMessageSize: 1024);
        var prefix = new byte[sizeof(int)];
        BinaryPrimitives.WriteInt32LittleEndian(prefix, 1025);

        // Only the prefix is sent, so a receiver that first buffered the message would time out here.
        await rawClient.SendAsync(prefix, WebSocketMessageType.Binary, endOfMessage: false, CancellationToken.None);

        await Assert.ThrowsAsync<InvalidDataException>(() => receiving.ReceiveAsync().WaitAsync(Timeout));
    }

    [Fact]
    public async Task Close_handshake_signals_the_end_of_the_channel()
    {
        var (client, server) = await CreatePairAsync();
        await using var receiving = Wrap(server);
        var closing = Wrap(client).DisposeAsync().AsTask();

        using var payload = await receiving.ReceiveAsync().WaitAsync(Timeout);

        Assert.Equal(0, payload.Length);
        await receiving.DisposeAsync().AsTask().WaitAsync(Timeout);
        await closing.WaitAsync(Timeout);
    }

    private static StreamConnection Wrap(WebSocket socket, int maxMessageSize = MessageFramer.MaxMessageSize) =>
        new(
            WebSocketStream.Create(socket, WebSocketMessageType.Binary, closeTimeout: TimeSpan.FromSeconds(1)),
            "websocket",
            maxMessageSize: maxMessageSize);

    private static async Task<(WebSocket Client, WebSocket Server)> CreatePairAsync()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var client = new TcpClient();
        await client.ConnectAsync((IPEndPoint)listener.LocalEndpoint);
        var server = await listener.AcceptTcpClientAsync();
        return (
            WebSocket.CreateFromStream(client.GetStream(), new WebSocketCreationOptions()),
            WebSocket.CreateFromStream(server.GetStream(), new WebSocketCreationOptions { IsServer = true }));
    }
}
