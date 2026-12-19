using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using DotBoxD.Transports.Tcp;
using Xunit;

namespace DotBoxD.Services.Tests.Coverage.Transport;

/// <summary>
/// The TCP transport is unauthenticated and unencrypted, so the port-only constructor must never expose
/// the listener beyond loopback; binding to all interfaces is an explicit opt-in.
/// </summary>
public sealed class TcpServerTransportBindAddressTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    [Fact]
    public async Task PortOnlyConstructor_BindsToIPv4Loopback_AndAcceptsLoopbackClients()
    {
        await using var server = new TcpServerTransport(0);
        await server.StartAsync().WaitAsync(Timeout);
        var endpoint = Assert.IsType<IPEndPoint>(server.LocalEndpoint);
        Assert.Equal(IPAddress.Loopback, endpoint.Address);

        await using var client = new TcpTransport("127.0.0.1", endpoint.Port);
        var acceptTask = server.AcceptAsync();
        await client.ConnectAsync().WaitAsync(Timeout);
        await using var accepted = await acceptTask.WaitAsync(Timeout);

        Assert.True(client.IsConnected);
    }

    [Fact]
    public async Task PortOnlyConstructor_IsNotReachableThroughNonLoopbackInterface()
    {
        await using var server = new TcpServerTransport(0);
        await server.StartAsync().WaitAsync(Timeout);
        var port = server.LocalEndpoint!.Port;

        // Hosts without a non-loopback IPv4 interface cannot exercise this; the address assertion in
        // PortOnlyConstructor_BindsToIPv4Loopback_AndAcceptsLoopbackClients still covers them.
        foreach (var address in GetNonLoopbackIPv4Addresses())
        {
            using var probe = new TcpClient(AddressFamily.InterNetwork);
            var ex = await Record.ExceptionAsync(() => probe.ConnectAsync(address, port).WaitAsync(Timeout));

            // Refused (RST) is the normal outcome; a local firewall that silently drops yields a timeout.
            // Either way the listener must not have accepted the connection.
            Assert.True(
                ex is SocketException or TimeoutException,
                $"Connecting to {address}:{port} should fail, but got: {ex?.GetType().Name ?? "success"}");
        }
    }

    [Theory]
    [InlineData("0.0.0.0")]
    [InlineData("127.0.0.1")]
    public async Task ExplicitAddressConstructor_BindsToTheRequestedAddress(string address)
    {
        var requested = IPAddress.Parse(address);
        await using var server = new TcpServerTransport(requested, 0);
        await server.StartAsync().WaitAsync(Timeout);

        Assert.Equal(requested, server.LocalEndpoint!.Address);
    }

    [Fact]
    public async Task ExplicitAnyAddress_AcceptsLoopbackClients()
    {
        await using var server = new TcpServerTransport(IPAddress.Any, 0);
        await server.StartAsync().WaitAsync(Timeout);
        Assert.Equal(IPAddress.Any, server.LocalEndpoint!.Address);

        await using var client = new TcpTransport("127.0.0.1", server.LocalEndpoint.Port);
        var acceptTask = server.AcceptAsync();
        await client.ConnectAsync().WaitAsync(Timeout);
        await using var accepted = await acceptTask.WaitAsync(Timeout);

        Assert.True(client.IsConnected);
    }

    private static IEnumerable<IPAddress> GetNonLoopbackIPv4Addresses()
        => NetworkInterface.GetAllNetworkInterfaces()
            .Where(nic => nic.OperationalStatus == OperationalStatus.Up
                && nic.NetworkInterfaceType != NetworkInterfaceType.Loopback)
            .SelectMany(nic => nic.GetIPProperties().UnicastAddresses)
            .Select(unicast => unicast.Address)
            .Where(ip => ip.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(ip))
            .ToList();
}
