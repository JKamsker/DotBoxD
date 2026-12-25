using DotBoxD.Isolation;
using DotBoxD.Services.Protocol;

namespace DotBoxD.Kernels.Tests.Isolation;

public sealed class WorkerRpcChannelCleanupFailureSurpriseTests
{
    [Fact]
    public async Task MalformedEnvelopeStillReportsProtocolFailureWhenOutputCleanupFails()
    {
        using var malformed = MessageFramer.FrameToPayload(3, MessageType.Request, [255, 255, 255, 127]);
        var cleanupFailure = new InvalidOperationException("output cleanup failed");
        var output = new ThrowingDisposeStream(cleanupFailure);
        var channel = new WorkerRpcChannel(new MemoryStream(malformed.Memory.ToArray()), output);

        var exception = await Assert.ThrowsAsync<InvalidDataException>(() => channel.ReceiveAsync());

        Assert.Contains("malformed", exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.True(output.DisposeAttempted);
    }

    [Fact]
    public async Task MalformedEnvelopeReportsProtocolFailureWhenOutputCleanupSucceeds()
    {
        using var malformed = MessageFramer.FrameToPayload(3, MessageType.Request, [255, 255, 255, 127]);
        var channel = new WorkerRpcChannel(new MemoryStream(malformed.Memory.ToArray()), Stream.Null);

        var exception = await Assert.ThrowsAsync<InvalidDataException>(() => channel.ReceiveAsync());

        Assert.Contains("malformed", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    private sealed class ThrowingDisposeStream(Exception failure) : MemoryStream
    {
        public bool DisposeAttempted { get; private set; }

        public override ValueTask DisposeAsync()
        {
            DisposeAttempted = true;
            return ValueTask.FromException(failure);
        }
    }
}
