using DotBoxD.Plugins;
using DotBoxD.Pushdown.Services;
using DotBoxD.Services.Peer;
using DotBoxD.Services.Testing;
using DotBoxD.Services.Transport;

namespace DotBoxD.Kernels.Tests.Plugins;

public sealed class PluginConnectionHostSessionOptionsTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    [Fact]
    public async Task The_connections_session_is_minted_with_the_given_options()
    {
        var (serverChannel, clientChannel) = InMemoryRpcChannel.CreatePair();
        using var server = PluginServer.Create(sessionOptions: new PluginSessionOptions { MaxOwnedKernels = 99 });
        var transport = new SingleConnectionServerTransport(serverChannel, ownsConnection: true);

        await using var host = await PluginConnectionHost<PluginSession>.StartAsync(
            server,
            transport,
            new PluginSessionOptions { KernelIdNamespace = "plugin-a", MaxOwnedKernels = 1 },
            static (_, session) => session);
        await using var client = await RpcMessagePackIpc.ConnectAsync(
            new SingleConnectionTransport(clientChannel, ownsConnection: true),
            new RpcPeerOptions { RequestTimeout = Timeout });

        var session = await host.Connected.WaitAsync(Timeout);
        Assert.Equal("plugin-a", session.KernelIdNamespace);
    }

    [Fact]
    public async Task Without_options_the_connections_session_has_no_namespace()
    {
        var (serverChannel, clientChannel) = InMemoryRpcChannel.CreatePair();
        using var server = PluginServer.Create();
        var transport = new SingleConnectionServerTransport(serverChannel, ownsConnection: true);

        await using var host = await PluginConnectionHost<PluginSession>.StartAsync(
            server,
            transport,
            static (_, session) => session);
        await using var client = await RpcMessagePackIpc.ConnectAsync(
            new SingleConnectionTransport(clientChannel, ownsConnection: true),
            new RpcPeerOptions { RequestTimeout = Timeout });

        Assert.Null((await host.Connected.WaitAsync(Timeout)).KernelIdNamespace);
    }
}
