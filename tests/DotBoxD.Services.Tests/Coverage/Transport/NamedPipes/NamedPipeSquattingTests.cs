using System.IO.Pipes;
using DotBoxD.Transports.NamedPipes;
using Xunit;

namespace DotBoxD.Services.Tests.Coverage.Transport;

/// <summary>A process that pre-creates the pipe name must not receive or proxy server traffic.</summary>
public sealed class NamedPipeSquattingTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    [Fact]
    public async Task First_accept_fails_when_another_server_already_owns_the_name()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var pipeName = CreatePipeName();
        await using var squatter = new NamedPipeServerStream(
            pipeName, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances,
            PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
        await using var server = new NamedPipeServerTransport(pipeName);
        await server.StartAsync();

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => server.AcceptAsync().WaitAsync(Timeout));
    }

    [Fact]
    public async Task Later_instances_coexist_with_accepted_connections()
    {
        var pipeName = CreatePipeName();
        await using var server = new NamedPipeServerTransport(pipeName);
        await server.StartAsync();
        await using var firstClient = new NamedPipeClientTransport(pipeName);
        await using var secondClient = new NamedPipeClientTransport(pipeName);

        var firstAccept = server.AcceptAsync();
        await firstClient.ConnectAsync().WaitAsync(Timeout);
        await using var first = await firstAccept.WaitAsync(Timeout);
        var secondAccept = server.AcceptAsync();
        await secondClient.ConnectAsync().WaitAsync(Timeout);
        await using var second = await secondAccept.WaitAsync(Timeout);

        Assert.True(first.IsConnected);
        Assert.True(second.IsConnected);
    }

    private static string CreatePipeName() => "dotboxd-squat-" + Guid.NewGuid().ToString("N");
}
