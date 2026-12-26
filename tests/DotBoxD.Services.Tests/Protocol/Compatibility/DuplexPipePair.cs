using System.IO.Pipes;

namespace DotBoxD.Services.Tests.Protocol.Compatibility;

/// <summary>Two connected ends of a local named pipe, without a DotBoxD channel on either.</summary>
internal sealed class DuplexPipePair : IAsyncDisposable
{
    // Without a buffer, a Windows pipe write completes only once the other end has read it.
    private const int BufferSize = 64 * 1024;

    private DuplexPipePair(NamedPipeServerStream server, NamedPipeClientStream client)
    {
        Server = server;
        Client = client;
    }

    internal NamedPipeServerStream Server { get; }

    internal NamedPipeClientStream Client { get; }

    internal static async Task<DuplexPipePair> ConnectAsync(CancellationToken ct)
    {
        var name = "dbx-compat-" + Guid.NewGuid().ToString("N");
        var server = new NamedPipeServerStream(name, PipeDirection.InOut, 1,
            PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly,
            BufferSize, BufferSize);
        var client = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
        var pair = new DuplexPipePair(server, client);
        try
        {
            await Task.WhenAll(server.WaitForConnectionAsync(ct), client.ConnectAsync(ct));
            return pair;
        }
        catch
        {
            await pair.DisposeAsync();
            throw;
        }
    }

    public async ValueTask DisposeAsync()
    {
        await Client.DisposeAsync();
        await Server.DisposeAsync();
    }
}
