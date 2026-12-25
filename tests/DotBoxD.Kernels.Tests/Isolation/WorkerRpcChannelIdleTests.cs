using DotBoxD.Isolation;
using DotBoxD.Services.Protocol;

namespace DotBoxD.Kernels.Tests.Isolation;

public sealed class WorkerRpcChannelIdleTests
{
    [Fact]
    public async Task Waiting_for_a_frame_has_no_idle_timeout()
    {
        using var frame = MessageFramer.FrameToPayload(3, MessageType.Cancel, []);
        var input = new TokenRecordingStream(frame.Memory.ToArray());
        await using var channel = new WorkerRpcChannel(input, Stream.Null);

        using var received = await channel.ReceiveAsync();

        // The caller's token cannot be cancelled, so a cancellable read token would be an idle timeout.
        Assert.NotEmpty(input.ReadTokens);
        Assert.All(input.ReadTokens, token => Assert.False(token.CanBeCanceled));
    }

    private sealed class TokenRecordingStream(byte[] content) : MemoryStream(content)
    {
        public List<CancellationToken> ReadTokens { get; } = [];

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            ReadTokens.Add(cancellationToken);
            return base.ReadAsync(buffer, cancellationToken);
        }
    }
}
