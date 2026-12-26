using DotBoxD.Services.Diagnostics;

namespace DotBoxD.Services.Peer;

/// <summary>
/// Cancels one admitted request when its grant expires, and remembers that expiry was the cause so the
/// dispatcher can answer the caller, who is still waiting. A cancel or revocation gets no answer.
/// </summary>
internal sealed class RpcGrantExpiry(CancellationTokenSource request, CancellationToken peerStopping) : IDisposable
{
    private static readonly TimeSpan MaxDelay = TimeSpan.FromMilliseconds(int.MaxValue);
    private Timer? _timer;
    private volatile bool _cancelledRequest;

    /// <summary>Whether the expiry, and not an earlier cancellation, ended the request.</summary>
    public bool CancelledRequest => _cancelledRequest;

    /// <summary>
    /// The token for the request's frame writes. On a custom channel a cancelled write may leave a partial
    /// frame, so expiry lets a started write finish; the built-in connections ignore the token once a write started.
    /// </summary>
    public CancellationToken WriteToken => peerStopping;

    /// <summary>Schedules the cancellation. Returns false when the grant already expired.</summary>
    public bool TrySchedule(DateTimeOffset expiresAt)
    {
        var remaining = expiresAt - DateTimeOffset.UtcNow;
        if (remaining <= TimeSpan.Zero)
        {
            return false;
        }

        // Clamping only cancels earlier, which keeps a very long grant fail-closed.
        _timer = new Timer(
            static state => ((RpcGrantExpiry)state!).Expire(),
            this,
            remaining < MaxDelay ? remaining : MaxDelay,
            Timeout.InfiniteTimeSpan);
        return true;
    }

    public void Dispose() => _timer?.Dispose();

    private void Expire()
    {
        if (request.IsCancellationRequested)
        {
            return;
        }

        _cancelledRequest = true;
        try
        {
            request.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // The request completed while its grant was expiring.
        }
        catch (AggregateException ex)
        {
            RpcDiagnostics.Report("Request cancellation callback failed at grant expiry", ex);
        }
    }
}
