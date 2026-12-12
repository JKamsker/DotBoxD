using System.Collections.Immutable;
using DotBoxD.UI;
using DotBoxD.UI.Runtime;

namespace DotBoxD.Kernels.Tests.UI.Lifecycle;

public sealed class UiSessionRejectedInputCorrectionCancellationTests
{
    [Fact]
    public async Task Rejected_input_does_not_acknowledge_or_publish_an_error_after_correction_cancellation()
    {
        using var sandbox = UiTestFixture.Sandbox();
        var renderer = new BlockingCorrectionRenderer();
        var session = await UiTestFixture.Host(sandbox).InstallAsync(UiTestFixture.Counter(), renderer, TestUiTransport.Echo());
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));

        try
        {
            renderer.Input.SetResult(new UiInput(NodeId: 6, PropertyId: UiPropertyId.Checked, Value: UiValue.FromString("invalid")));
            await renderer.CorrectionStarted.Task.WaitAsync(timeout.Token);

            var disposal = session.DisposeAsync().AsTask();
            await renderer.CorrectionCancelled.Task.WaitAsync(timeout.Token);
            renderer.ReleaseCorrection.SetResult();
            await disposal.WaitAsync(timeout.Token);

            Assert.True(session.IsDisconnected);
            Assert.Equal(0, renderer.Acknowledgements);
            Assert.Null(session.LastInputError);
        }
        finally
        {
            renderer.ReleaseCorrection.TrySetResult();
            await session.DisposeAsync();
        }
    }

    private sealed class BlockingCorrectionRenderer : IUiRenderer, IUiInputSource
    {
        private UiInput? _input;

        public TaskCompletionSource<UiInput> Input { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource CorrectionStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource CorrectionCancelled { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource ReleaseCorrection { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public int Acknowledgements { get; private set; }

        public async ValueTask<UiInput> ReadAsync(CancellationToken cancellationToken)
        {
            if (_input is not null)
            { await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken); }
            return _input = await Input.Task.WaitAsync(cancellationToken);
        }

        public ValueTask MaterializeAsync(UiPackage package, ImmutableArray<UiPropertyValue> values, CancellationToken cancellationToken)
            => ValueTask.CompletedTask;

        public async ValueTask UpdateAsync(ImmutableArray<UiPropertyValue> changes, CancellationToken cancellationToken)
        {
            CorrectionStarted.TrySetResult();
            using var registration = cancellationToken.Register(() => CorrectionCancelled.TrySetResult());
            await ReleaseCorrection.Task;
        }

        public ValueTask AcknowledgeAsync(UiInput input, CancellationToken cancellationToken)
        {
            Acknowledgements++;
            return ValueTask.CompletedTask;
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
