using DotBoxD.Services.Streaming.Core;
using Xunit;

namespace DotBoxD.Services.Tests.Streaming.Lifecycle.Outbound;

/// <summary>
/// An outbound stream's pump waits for credit. When the remote side cancels the stream and the call then ends, the
/// stream's state is cancelled and disposed back to back, while the pump is still on its way out of that wait.
/// </summary>
public sealed class RpcStreamSendStateDisposeTests
{
    // Disposing the credit semaphore right after cancelling used to strand the waiter: SemaphoreSlim found it gone
    // from its list and waited for a release that could no longer come. The pump then never ended, never sent the
    // terminal frame its receiver was waiting for, and was leaked.
    [Fact]
    public async Task A_pump_waiting_for_credit_ends_when_its_stream_is_disposed()
    {
        for (var attempt = 0; attempt < 500; attempt++)
        {
            var state = new RpcStreamSendState(streamId: 1, CancellationToken.None);
            var waiting = state.WaitForCreditAsync(state.Token);

            state.Dispose();

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting.WaitAsync(TimeSpan.FromSeconds(10)));
        }
    }

    [Fact]
    public async Task A_pump_waiting_for_credit_ends_when_the_remote_cancel_is_followed_by_disposal()
    {
        for (var attempt = 0; attempt < 500; attempt++)
        {
            var state = new RpcStreamSendState(streamId: 1, CancellationToken.None);
            var waiting = state.WaitForCreditAsync(state.Token);

            state.CancelInBackground();
            state.Dispose();

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting.WaitAsync(TimeSpan.FromSeconds(10)));
        }
    }

    [Fact]
    public async Task A_wait_without_its_own_token_ends_with_the_stream_and_a_wait_after_disposal_is_refused()
    {
        var state = new RpcStreamSendState(streamId: 1, CancellationToken.None);
        var waiting = state.WaitForCreditAsync(CancellationToken.None);

        state.Dispose();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting.WaitAsync(TimeSpan.FromSeconds(10)));
        await Assert.ThrowsAsync<ObjectDisposedException>(() => state.WaitForCreditAsync(CancellationToken.None));
    }
}
