using System.Buffers;
using DotBoxD.Services.Protocol;
using DotBoxD.Services.Serialization;
using DotBoxD.Services.Server;
using DotBoxD.Services.Streaming.Remote;

namespace DotBoxD.Services.Tests.Streaming.Budget;

/// <summary>
/// Hand-written dispatcher whose handlers, like generated ones, never dispose their stream arguments. Each method
/// takes one binary stream whose id is the argument: <c>Header</c> reads a few bytes of a <see cref="Stream"/> and
/// returns, <c>Peek</c> reads a <see cref="System.IO.Pipelines.Pipe"/> once without consuming and returns (leaving its
/// pump parked on a full pipe), and <c>Upload</c> reads the stream to the end and returns its byte count.
/// </summary>
internal sealed class AbandoningStreamDispatcher : IServiceDispatcher, IInboundStreamMetadataDispatcher
{
    public const string Name = "Abandoning";

    public string ServiceName => Name;

    public bool TryGetInboundStreamCounts(string methodName, out int binaryStreams, out int itemStreams)
    {
        itemStreams = 0;
        binaryStreams = 1;
        return methodName is "Header" or "Peek" or "Upload";
    }

    public Task DispatchAsync(
        string method,
        ReadOnlyMemory<byte> payload,
        ISerializer serializer,
        IInstanceRegistry registry,
        IBufferWriter<byte> output,
        CancellationToken ct = default) =>
        throw new NotSupportedException("Streaming dispatch only.");

    public async Task DispatchAsync(
        string method,
        ReadOnlyMemory<byte> payload,
        ISerializer serializer,
        IInstanceRegistry registry,
        IBufferWriter<byte> output,
        IRpcStreamingContext streaming,
        CancellationToken ct = default)
    {
        var handle = new RpcStreamHandle(serializer.Deserialize<int>(payload), RpcStreamKind.Binary);
        var result = method switch
        {
            "Header" => await ReadHeaderAsync(streaming.GetStream(handle), ct).ConfigureAwait(false),
            "Peek" => await PeekAsync(streaming.GetPipe(handle), ct).ConfigureAwait(false),
            _ => await ReadAllAsync(streaming.GetStream(handle), ct).ConfigureAwait(false),
        };
        serializer.Serialize(output, result);
    }

    private static async Task<int> ReadHeaderAsync(Stream stream, CancellationToken ct)
    {
        var header = new byte[16];
        return await stream.ReadAsync(header, ct).ConfigureAwait(false);
    }

    private static async Task<int> PeekAsync(System.IO.Pipelines.Pipe pipe, CancellationToken ct)
    {
        var read = await pipe.Reader.ReadAsync(ct).ConfigureAwait(false);
        return (int)read.Buffer.Length;
    }

    private static async Task<int> ReadAllAsync(Stream stream, CancellationToken ct)
    {
        await using (stream.ConfigureAwait(false))
        {
            var buffer = new byte[64 * 1024];
            var total = 0;
            int read;
            while ((read = await stream.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
            {
                total += read;
            }

            return total;
        }
    }
}
