---
title: 'RPC channels quick start'
---
> **New to DotBoxD?** Start with [Getting started](/getting-started/) and the [Tutorials](/tutorials/).
> This page and the rest of this section are the production deep dive for the RPC channel layer -
> transports, codecs, and the generated registry. For choosing between transports, see
> [Channels & transports](/concepts/channels-transports/).

Get an RPC service running over TCP in 5 minutes.

Reach for RPC channels when you want request/response host capabilities behind a shared contract:
one C# interface compiles to a typed proxy plus dispatcher, so you get type-safe interop with no
hand-written marshaling and no runtime reflection on the hot path. The interface is the single source
of truth; AOT/IL2CPP deployments additionally require generated codec formatters, explicit registry
rooting, and validation in the consumer build. Prefer an
[event pipeline](/tutorials/event-pipeline-runlocal/) instead when the host should receive
only server-side filtered and projected data over a one-way push, or
[pushdown](/concepts/pushdown/) when you need to collapse N round-trips into one server-side batch.

## 1. Define Your Service Contract

Create a shared library with your service interface:

```csharp
// Shared/IMyService.cs
using DotBoxD.Services.Attributes;
using MessagePack;

[RpcService]
public interface IMyService
{
    Task<GreetingResponse> GreetAsync(GreetingRequest request, CancellationToken ct = default);
}

[MessagePackObject]
public class GreetingRequest
{
    [Key(0)] public string Name { get; set; } = "";
}

[MessagePackObject]
public class GreetingResponse
{
    [Key(0)] public string Message { get; set; } = "";
    [Key(1)] public DateTime ServerTime { get; set; }
}
```

## 2. Implement the Server

```csharp
// Server/MyService.cs
public class MyService : IMyService
{
    public Task<GreetingResponse> GreetAsync(GreetingRequest request, CancellationToken ct)
    {
        return Task.FromResult(new GreetingResponse
        {
            Message = $"Hello, {request.Name}!",
            ServerTime = DateTime.UtcNow
        });
    }
}

// Server/Program.cs
using DotBoxD.Services;
using DotBoxD.Services.Generated;
using DotBoxD.Codecs.MessagePack;
using DotBoxD.Transports.Tcp;

// A host turns every accepted connection into a peer.
// Each peer provides your service; the generated ProvideMyService extension wires it up.
// TcpServerTransport(port) listens on loopback (127.0.0.1) only.
await using var host = RpcHost
    .Listen(new TcpServerTransport(5050), new MessagePackRpcSerializer())
    .ForEachPeer(peer => peer.ProvideMyService(new MyService()));

await host.StartAsync();
Console.WriteLine("Server running on 127.0.0.1:5050");
Console.ReadLine();

await host.StopAsync(); // DisposeAsync also stops the host
```

:::caution[The TCP transport has no authentication or encryption]
Any peer that can reach the listening port gets cleartext access to every service the host provides.
That is why `new TcpServerTransport(port)` binds to `IPAddress.Loopback` only. To accept connections
from other machines, opt in explicitly with an address - for example
`new TcpServerTransport(IPAddress.Any, 5050)` - and only do so when your application authenticates
peers itself and the traffic is encrypted. The [transport security](/security/transport/) page has a tested
mutual-TLS setup. For same-machine IPC, prefer the [named-pipe transport](/channels/named-pipe-transport/).
:::

## 3. Create the Client

```csharp
// Client/Program.cs
using DotBoxD.Services;
using DotBoxD.Services.Generated;
using DotBoxD.Codecs.MessagePack;
using DotBoxD.Transports.Tcp;

var transport = new TcpTransport("127.0.0.1", 5050); // matches the loopback-only server
await transport.ConnectAsync();

// Over a connection, an RpcPeer can both provide and get services.
// RejectInboundCalls signals a get-only intent (this side never serves calls).
await using var peer = RpcPeer
    .Over(transport.Connection!, new MessagePackRpcSerializer(),
          new RpcPeerOptions { RejectInboundCalls = true })
    .Start();

var service = peer.GetMyService();
var response = await service.GreetAsync(new GreetingRequest { Name = "World" });

Console.WriteLine(response.Message);  // "Hello, World!"
Console.WriteLine(response.ServerTime);
```

## 4. Run It

```bash
# Terminal 1: Start server
dotnet run --project Server

# Terminal 2: Run client
dotnet run --project Client
```

## Project References

Your shared project needs these references:

> These `ProjectReference`s assume you are building inside the cloned DotBoxD repo; if you installed from NuGet ([getting started](/getting-started/)), reference the packages instead - the `DotBoxD.Services` package bundles `DotBoxD.Services.SourceGenerator` as an analyzer automatically, so you never add the generator as a standalone reference.

```xml
<ItemGroup>
  <PackageReference Include="MessagePack" Version="3.1.13" />
  <ProjectReference Include="../DotBoxD.Services/DotBoxD.Services.csproj" />
  <ProjectReference Include="../DotBoxD.Services.SourceGenerator/DotBoxD.Services.SourceGenerator.csproj"
                    OutputItemType="Analyzer"
                    ReferenceOutputAssembly="false" />
</ItemGroup>
```

Server and client projects reference:
- Your shared project
- `DotBoxD.Transports.Tcp`
- `DotBoxD.Codecs.MessagePack`

For process-local IPC, use the dedicated named-pipe package instead of TCP:

```sh
dotnet add package DotBoxD.Transports.NamedPipes --prerelease
```

```csharp
using DotBoxD.Transports.NamedPipes;

var serverTransport = new NamedPipeServerTransport("my-app-rpc");
var clientTransport = new NamedPipeClientTransport("my-app-rpc");
```

## What Gets Generated?

The source generator creates:

1. **Proxy** (`MyServiceProxy`) - Caller-side stub that serializes calls
2. **Dispatcher** (`MyServiceDispatcher`) - Provider-side router that deserializes and invokes
3. **Extensions** (`peer.GetMyService()`, `peer.ProvideMyService(impl)`) - Convenience methods on `RpcPeer`
4. **Registry factory** (internal `DotBoxDGenerated`) - Assembly-local factories backed by generated delegates
5. **Service catalog** (`GeneratedServiceRegistry.GetServices(assembly)`) - Array-backed `GeneratedService` descriptors
6. **Registration sink** (`GeneratedServiceRegistry.RegisterServices(assemblies, sink)`) - Direct generic calls for service/proxy registrations
7. **Generated implementation sink** (`GeneratedServiceRegistry.RegisterGeneratedServices(assemblies, sink)`) - Direct generic calls for service/proxy/dispatcher registrations

You can use the public runtime registry when building framework-style APIs:

```csharp
using DotBoxD.Services.Generated;

// CreateProxy takes an IRpcInvoker - pass an RpcPeer.
var proxy = GeneratedServiceRegistry.CreateProxy<IMyService>(peer);
var dispatcher = GeneratedServiceRegistry.CreateDispatcher<IMyService>(new MyService());

foreach (var service in GeneratedServiceRegistry.GetServices(typeof(IMyService).Assembly))
{
    Console.WriteLine($"{service.ServiceType.Name}: {service.ProxyType.Name}");
}
```

For DI containers or host registries that need generic service/implementation pairs,
implement `IRpcServiceRegistrationSink` and pass it to the generated callback:

```csharp
using DotBoxD.Services.Generated;

public sealed class MySink : IRpcServiceRegistrationSink
{
    public void AddService<TService, TImplementation>()
        where TService : class
        where TImplementation : TService
    {
        // Register TService -> TImplementation in the host container.
    }
}

GeneratedServiceRegistry.RegisterServices(new[] { typeof(IMyService).Assembly }, new MySink());
```

If the host needs both generated implementation types, use
`IRpcGeneratedServiceRegistrationSink`:

```csharp
using DotBoxD.Services.Generated;
using DotBoxD.Services.Server;

public sealed class GeneratedSink : IRpcGeneratedServiceRegistrationSink
{
    public void AddService<TService, TProxy, TDispatcher>()
        where TService : class
        where TProxy : TService
        where TDispatcher : IServiceDispatcher
    {
        // Register TService -> TProxy and TDispatcher without scanning assemblies.
    }
}

GeneratedServiceRegistry.RegisterGeneratedServices(new[] { typeof(IMyService).Assembly }, new GeneratedSink());
```

## Next Steps

- [Unity Integration Guide](/channels/unity-integration/) - Full Unity setup
- [Transport security](/security/transport/) - Mutual TLS for connections that leave the machine
- [WebSocket](/channels/websocket-setup/) - RPC over a WebSocket
- [Generated Service Registry](https://github.com/JKamsker/DotBoxD/blob/main/docs/channels/generated-service-registry.md) - Factory and registry usage
- [Named Pipe Transport](/channels/named-pipe-transport/) - Local IPC setup
- [Samples](/examples/) - Working examples
- [API Reference](/channels/api-reference/) - Detailed API docs
