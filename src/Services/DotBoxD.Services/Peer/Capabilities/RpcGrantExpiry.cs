namespace DotBoxD.Services.Peer;

internal static class RpcGrantExpiry
{
    private static readonly TimeSpan MaxDelay = TimeSpan.FromMilliseconds(int.MaxValue);

    /// <summary>
    /// Cancels <paramref name="requestCancellation"/> when the grant expires. Returns false when the
    /// grant already expired or the request has no cancellation state that could enforce the expiry.
    /// </summary>
    public static bool TrySchedule(DateTimeOffset expiresAt, CancellationTokenSource? requestCancellation)
    {
        var remaining = expiresAt - DateTimeOffset.UtcNow;
        if (remaining <= TimeSpan.Zero || requestCancellation is null)
        {
            return false;
        }

        // Clamping only cancels earlier, which keeps a very long grant fail-closed.
        requestCancellation.CancelAfter(remaining < MaxDelay ? remaining : MaxDelay);
        return true;
    }
}
