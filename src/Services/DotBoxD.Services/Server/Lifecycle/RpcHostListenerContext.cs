using DotBoxD.Services.Transport;

namespace DotBoxD.Services.Server;

/// <summary>
/// Stops the listener once per run and tracks which listener teardown call the current flow runs
/// inside, so a listener that calls back into its host does not wait for the operation that is
/// waiting for the listener.
/// </summary>
internal sealed class RpcHostListenerContext
{
    private readonly AsyncLocal<bool> _stoppingListener = new();
    private readonly AsyncLocal<bool> _disposingListener = new();
    private int _stopped;

    internal bool IsStoppingListener => _stoppingListener.Value;

    internal bool IsDisposingListener => _disposingListener.Value;

    internal void ResetStop() => Volatile.Write(ref _stopped, 0);

    internal bool TryClaimStop() => Interlocked.Exchange(ref _stopped, 1) == 0;

    /// <summary>Stops the listener unless this run already did. A failed stop can be tried again.</summary>
    internal async Task StopListenerOnceAsync(IServerTransport listener, CancellationToken ct)
    {
        if (!TryClaimStop())
        {
            return;
        }

        _stoppingListener.Value = true;
        try
        {
            await listener.StopAsync(ct).ConfigureAwait(false);
        }
        catch
        {
            ResetStop();
            throw;
        }
        finally
        {
            _stoppingListener.Value = false;
        }
    }

    internal async Task DisposeListenerAsync(IAsyncDisposable listener)
    {
        _disposingListener.Value = true;
        try
        {
            await listener.DisposeAsync().ConfigureAwait(false);
        }
        finally
        {
            _disposingListener.Value = false;
        }
    }
}
