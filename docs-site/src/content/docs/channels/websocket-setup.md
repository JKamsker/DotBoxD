---
title: 'WebSocket'
description: 'DotBoxD ships no WebSocket transport. On .NET 10 two public types are enough to run RPC over one.'
---
DotBoxD does not ship a WebSocket transport. Reach for a WebSocket when the other end is a browser or when only
HTTP gets through; otherwise use [named pipes](/channels/named-pipe-transport/) or
[TLS over TCP](/security/transport/).

## .NET 10 on both ends

.NET 10 can present a `WebSocket` as a `Stream`, and `StreamConnection` turns any stream into a DotBoxD channel:

```csharp
using System.Net.WebSockets;
using System.Security.Claims;
using DotBoxD.Codecs.MessagePack;
using DotBoxD.Services.Generated;
using DotBoxD.Services.Peer;
using DotBoxD.Services.Transport;

static StreamConnection Wrap(WebSocket socket, string remoteEndpoint) =>
    new(
        WebSocketStream.Create(socket, WebSocketMessageType.Binary, closeTimeout: TimeSpan.FromSeconds(5)),
        remoteEndpoint);
```

`StreamConnection` reads the length of a frame first and refuses one above its `maxMessageSize` before it
buffers the body. The [tests for this composition](https://github.com/JKamsker/DotBoxD/blob/main/tests/DotBoxD.Kernels.Tests/Runtime/Transport/WebSocketStreamConnectionTests.cs)
cover large frames, oversized frames and closing. The snippets below show how to use it and are not compiled in
the repository.

In ASP.NET Core, authenticate the request before you accept the upgrade. This needs an authentication scheme and
`AddAuthorization()` in your service setup:

```csharp
app.UseWebSockets();
app.Map("/rpc", async context =>
{
    if (!context.WebSockets.IsWebSocketRequest)
    {
        context.Response.StatusCode = StatusCodes.Status400BadRequest;
        return;
    }

    var user = context.User.FindFirstValue(ClaimTypes.NameIdentifier);
    if (user is null)
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        return;
    }

    using var socket = await context.WebSockets.AcceptWebSocketAsync();
    await using var connection = Wrap(socket, user);
    var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    await using var peer = RpcPeer
        .Over(connection, new MessagePackRpcSerializer())
        .ProvideMyService(new MyService());
    peer.Disconnected += (_, _) => closed.TrySetResult();
    peer.Start();

    // Ends when the peer leaves, the request is aborted, or the application shuts down.
    using var ending = CancellationTokenSource.CreateLinkedTokenSource(
        context.RequestAborted, app.Lifetime.ApplicationStopping);
    await closed.Task.WaitAsync(ending.Token).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
}).RequireAuthorization();
```

On the client:

```csharp
using var socket = new ClientWebSocket();
socket.Options.SetRequestHeader("Authorization", $"Bearer {accessToken}"); // whatever your scheme expects
await socket.ConnectAsync(new Uri("wss://host.example.com/rpc"), ct);
await using var connection = Wrap(socket, "host.example.com");
await using var peer = RpcPeer
    .Over(connection, new MessagePackRpcSerializer(), new RpcPeerOptions { RejectInboundCalls = true })
    .Start();
```

- A connection that receives nothing for 30 seconds is closed. If yours sit idle, pass
  `frameReadIdleTimeout: Timeout.InfiniteTimeSpan` to `StreamConnection` on both ends, and set `KeepAliveInterval` and
  `KeepAliveTimeout` in the WebSocket options so that a vanished peer is still noticed.
- When the server ends the connection, the client can raise `ReadError` with a `WebSocketException` before
  `Disconnected`.
- Use `wss://` anywhere but on your own machine.
- Browsers send cookies with cross-site WebSocket requests and do not apply CORS to them. If you authenticate
  with cookies, set `WebSocketOptions.AllowedOrigins`.

## Unity WebGL, browsers and older .NET

There is no maintained adapter for these. Implement
[`IRpcChannel`](https://github.com/JKamsker/DotBoxD/blob/main/src/Services/DotBoxD.Services/Transport/IRpcChannel.cs) over the WebSocket library of your
platform. The adapter has to:

- return exactly one complete DotBoxD frame from each `ReceiveAsync`, however the WebSocket messages were split,
  and an empty `Payload` once the socket is closed. The caller disposes the payload;
- check the frame's 4-byte little-endian length prefix against your limit **before** buffering the body;
- send one frame at a time, and close the connection when a send fails or is cancelled part way;
- end pending receives when it is disposed.

Pass it to `RpcPeer.Over`. If the platform can give you a `Stream`, prefer `StreamConnection`, which already does
all of this.
