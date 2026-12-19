using System.Buffers;
using DotBoxD.Services.Protocol;
using DotBoxD.Services.Serialization;
using DotBoxD.Services.Server;
using DotBoxD.Services.Streaming.Remote;

namespace DotBoxD.Services.Tests.Streaming.Admission;

/// <summary>
/// Hand-written dispatcher with stream metadata: <c>Hold</c> (no streams) blocks until released, and
/// <c>Upload</c> (one binary stream, its id passed as the argument) claims the stream and returns its byte count.
/// </summary>
internal sealed class HoldingStreamDispatcher : IServiceDispatcher, IInboundStreamMetadataDispatcher
{
    public const string Name = "Holding";

    private readonly TaskCompletionSource _release = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public TaskCompletionSource HoldEntered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public string ServiceName => Name;

    public void Release() => _release.TrySetResult();

    public bool TryGetInboundStreamCounts(string methodName, out int binaryStreams, out int itemStreams)
    {
        itemStreams = 0;
        binaryStreams = methodName == "Upload" ? 1 : 0;
        return methodName is "Upload" or "Hold";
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
        if (method == "Hold")
        {
            HoldEntered.TrySetResult();
            await _release.Task.WaitAsync(ct).ConfigureAwait(false);
            serializer.Serialize(output, 0);
            return;
        }

        var streamId = serializer.Deserialize<int>(payload);
        await using var stream = streaming.GetStream(new RpcStreamHandle(streamId, RpcStreamKind.Binary));
        var buffer = new byte[64 * 1024];
        var total = 0;
        int read;
        while ((read = await stream.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
        {
            total += read;
        }

        serializer.Serialize(output, total);
    }
}
