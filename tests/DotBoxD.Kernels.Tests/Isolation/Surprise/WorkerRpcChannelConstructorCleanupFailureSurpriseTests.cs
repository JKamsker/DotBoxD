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
        Assert.Equal(1, output.DisposeAttempts);
        Assert.Equal(1, input.DisposeAttempts);
    }

    private sealed class TrackingStream : MemoryStream
    {
        private readonly Exception? _disposeFailure;

        public TrackingStream(Exception? disposeFailure = null)
        {
            _disposeFailure = disposeFailure;
        }

        public int DisposeAttempts { get; private set; }

        protected override void Dispose(bool disposing)
        {
            DisposeAttempts++;
            base.Dispose(disposing);
            if (_disposeFailure is not null)
            {
                throw _disposeFailure;
            }
        }
    }
}
