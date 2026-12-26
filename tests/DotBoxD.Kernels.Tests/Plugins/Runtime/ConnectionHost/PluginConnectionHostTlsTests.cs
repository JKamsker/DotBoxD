using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using DotBoxD.Plugins;
using DotBoxD.Pushdown.Services;
using DotBoxD.Services.Peer;
using DotBoxD.Services.Tests.Transport.Security;
using DotBoxD.Services.Transport;

namespace DotBoxD.Kernels.Tests.Plugins;

public sealed class PluginConnectionHostTlsTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(15);

    [Fact]
    public async Task Refused_peer_does_not_take_the_single_plugin_slot()
    {
        using var authority = new TestCertificateAuthority();
        var plugin = authority.IssueClient("plugin");
        var pluginHash = plugin.GetCertHashString(HashAlgorithmName.SHA256);
        var refused = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var transport = new TlsServerTransport(
            new IPEndPoint(IPAddress.Loopback, 0),
            authority.ServerOptions(authority.IssueServer("localhost")),
            certificate => certificate.GetCertHashString(HashAlgorithmName.SHA256) == pluginHash ? "plugin" : null)
        {
            ConnectionRefused = _ => refused.TrySetResult()
        };
        using var server = PluginServer.Create();
        await using var host = await PluginConnectionHost<string>.StartAsync(
            server,
            transport,
            static (peer, _) => peer.RemoteEndpoint);

        // Same trusted authority, but not the expected plugin, and it dials first.
        await using var stranger = await TryConnectAsync(authority.IssueClient("stranger"));
        await refused.Task.WaitAsync(Timeout);
        Assert.False(host.Connected.IsCompleted);

        await using var connection = await ConnectAsync(plugin);
        await using var session = await RpcMessagePackIpc.ConnectAsync(
            new SingleConnectionTransport(connection),
            new RpcPeerOptions { RequestTimeout = Timeout });
        Assert.Equal("plugin", await host.Connected.WaitAsync(Timeout));

        Task<StreamConnection> ConnectAsync(X509Certificate2 certificate) => TlsClient.ConnectAsync(
            "127.0.0.1", transport.LocalEndpoint.Port, authority.ClientOptions(certificate), Timeout);

        async Task<StreamConnection?> TryConnectAsync(X509Certificate2 certificate)
        {
            try
            {
                return await ConnectAsync(certificate);
            }
            catch (IOException)
            {
                return null; // The refusal can arrive while the client is still connecting.
            }
        }
    }
}
