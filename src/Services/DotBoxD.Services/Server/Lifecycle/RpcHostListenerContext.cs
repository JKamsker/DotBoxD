using DotBoxD.Services.Transport;

namespace DotBoxD.Services.Server;

/// <summary>
/// Tracks which listener teardown call the current flow runs inside, so a listener that calls back
/// into its host does not wait for the operation that is waiting for the listener.
/// </summary>
internal sealed class RpcHostListenerContext
{
    private readonly AsyncLocal<bool> _stoppingListener = new();
    private readonly AsyncLocal<bool> _disposingListener = new();

    internal bool IsStoppingListener => _stoppingListener.Value;

    internal bool IsDisposingListener => _disposingListener.Value;

    internal async Task StopListenerAsync(IServerTransport listener, CancellationToken ct)
    {
        _stoppingListener.Value = true;
        try
        {
            await listener.StopAsync(ct).ConfigureAwait(false);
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
