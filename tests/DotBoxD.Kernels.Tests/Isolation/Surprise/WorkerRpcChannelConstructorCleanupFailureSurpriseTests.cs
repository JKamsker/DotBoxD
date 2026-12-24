using DotBoxD.Isolation;

namespace DotBoxD.Kernels.Tests.Isolation.Surprise;

public sealed class WorkerRpcChannelConstructorCleanupFailureSurpriseTests
{
    [Fact]
    public void NullAuthenticatedSessionStillReportsValidationAfterWriterCleanupFailure()
    {
        var input = new TrackingStream();
        var output = new TrackingStream(new InvalidOperationException("writer cleanup sentinel"));

        var failure = Record.Exception(() => new WorkerRpcChannel(
            input,
            output,
            authenticatedSession: null!));

        Assert.IsType<ArgumentNullException>(failure);
        Assert.Equal(1, output.AsyncDisposeAttempts);
        Assert.Equal(1, input.AsyncDisposeAttempts);
    }

    private sealed class TrackingStream : MemoryStream
    {
        private readonly Exception? _disposeFailure;

        public TrackingStream(Exception? disposeFailure = null)
        {
            _disposeFailure = disposeFailure;
        }

        public int AsyncDisposeAttempts { get; private set; }

        public override ValueTask DisposeAsync()
        {
            AsyncDisposeAttempts++;
            return _disposeFailure is null
                ? base.DisposeAsync()
                : ValueTask.FromException(_disposeFailure);
        }
    }
}
