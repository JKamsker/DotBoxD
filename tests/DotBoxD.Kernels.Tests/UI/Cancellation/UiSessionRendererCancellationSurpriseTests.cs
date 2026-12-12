using System.Collections.Immutable;
using DotBoxD.UI;
using DotBoxD.UI.Runtime;

namespace DotBoxD.Kernels.Tests.UI.Cancellation;

public sealed class UiSessionRendererCancellationSurpriseTests
{
    [Fact]
    public async Task Renderer_cancellation_after_state_commit_cancels_the_call_without_disconnect()
    {
        using var sandbox = UiTestFixture.Sandbox();
        using var caller = new CancellationTokenSource();
        var renderer = new CancellingRenderer(caller);
        await using var session = await UiTestFixture.Host(sandbox)
            .InstallAsync(UiTestFixture.Counter(), renderer, TestUiTransport.Echo());

        var exception = await Assert.ThrowsAsync<OperationCanceledException>(
            () => session.SetInputAsync(4, UiPropertyId.Text, UiValue.FromString("after"), caller.Token).AsTask());

        Assert.Equal(caller.Token, exception.CancellationToken);
        Assert.Equal(1, renderer.Updates);
        Assert.False(session.IsDisconnected);

        var snapshot = await session.SnapshotAsync();
        Assert.Equal(1, snapshot.Version);
        Assert.Equal("after", UiTestFixture.Slot(snapshot, 2).Text);
    }

    private sealed class CancellingRenderer(CancellationTokenSource caller) : IUiRenderer
    {
        public int Updates { get; private set; }

        public ValueTask MaterializeAsync(
            UiPackage package, ImmutableArray<UiPropertyValue> values, CancellationToken cancellationToken)
            => ValueTask.CompletedTask;

        public ValueTask UpdateAsync(ImmutableArray<UiPropertyValue> changes, CancellationToken cancellationToken)
        {
            Updates++;
            caller.Cancel();
            return ValueTask.CompletedTask;
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
