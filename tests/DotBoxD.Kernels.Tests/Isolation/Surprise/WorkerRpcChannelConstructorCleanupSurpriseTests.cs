using DotBoxD.Capabilities;
using DotBoxD.Isolation;

namespace DotBoxD.Kernels.Tests.Isolation.Surprise;

public sealed class WorkerRpcChannelConstructorCleanupSurpriseTests
{
    [Fact]
    public void NullAuthenticatedSessionDisposesBothOwnedStreams()
    {
        var input = new TrackingStream();
        var output = new TrackingStream();

        Assert.Throws<ArgumentNullException>(() => new WorkerRpcChannel(
            input,
            output,
            authenticatedSession: null!));

        Assert.True(input.IsDisposed);
        Assert.True(output.IsDisposed);
    }

    [Fact]
    public void NullOutputDisposesAlreadyCreatedInputConnection()
    {
        var input = new TrackingStream();
        var session = new CapabilitySession(new PluginIdentity("constructor-cleanup", "1"), 1);

        Assert.Throws<ArgumentNullException>(() => new WorkerRpcChannel(
            input,
            output: null!,
            authenticatedSession: session));

        Assert.True(input.IsDisposed);
    }

    [Theory]
    [InlineData(1, 128)]
    [InlineData(WorkerIpcProtocol.DefaultMaxFrameBytes, 0)]
    public void InvalidLimitsDisposeBothOwnedStreams(int maxFrameBytes, int maxFramesPerSecond)
    {
        var input = new TrackingStream();
        var output = new TrackingStream();

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new WorkerRpcChannel(input, output, maxFrameBytes, maxFramesPerSecond));

        Assert.True(input.IsDisposed);
        Assert.True(output.IsDisposed);
    }

    private sealed class TrackingStream : MemoryStream
    {
        public bool IsDisposed { get; private set; }

        protected override void Dispose(bool disposing)
        {
            IsDisposed = true;
            base.Dispose(disposing);
        }

        public override ValueTask DisposeAsync()
        {
            IsDisposed = true;
            return base.DisposeAsync();
        }
    }
}
