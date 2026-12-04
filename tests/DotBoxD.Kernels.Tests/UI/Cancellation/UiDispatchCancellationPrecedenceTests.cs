using DotBoxD.UI;

namespace DotBoxD.Kernels.Tests.UI.Cancellation;

public sealed class UiDispatchCancellationPrecedenceTests
{
    [Fact]
    public async Task Remote_renderer_cancellation_after_state_commit_preserves_the_caller_token()
    {
        using var sandbox = UiTestFixture.Sandbox();
        using var caller = new CancellationTokenSource();
        var renderer = new RecordingUiRenderer { OnUpdate = caller.Cancel };
        var remote = new TestUiTransport((request, _) => ValueTask.FromResult(
            UiTestFixture.Reply(request, new UiStateValue(2, UiValue.FromString("after")))));
        await using var session = await UiTestFixture.Host(sandbox)
            .InstallAsync(UiTestFixture.Counter(), renderer, remote);

        var exception = await Assert.ThrowsAsync<OperationCanceledException>(
            () => session.DispatchAsync(2, caller.Token).AsTask());

        Assert.Equal(caller.Token, exception.CancellationToken);
        Assert.False(session.IsDisconnected);
        Assert.Equal("after", UiTestFixture.Slot(await session.SnapshotAsync(), 2).Text);
    }

    [Fact]
    public async Task Local_renderer_disposal_after_state_commit_preserves_the_disconnection_error()
    {
        using var sandbox = UiTestFixture.Sandbox();
        var renderer = new RecordingUiRenderer();
        await using var session = await UiTestFixture.Host(sandbox)
            .InstallAsync(UiTestFixture.Counter(), renderer, TestUiTransport.Echo());
        renderer.OnUpdate = () => _ = session.DisposeAsync();

        await Assert.ThrowsAsync<ObjectDisposedException>(() => session.DispatchAsync(1).AsTask());

        await session.DisposeAsync();
        Assert.True(session.IsDisconnected);
    }
}
