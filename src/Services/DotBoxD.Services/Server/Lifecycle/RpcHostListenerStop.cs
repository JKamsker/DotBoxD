using DotBoxD.Services.Transport;

namespace DotBoxD.Services.Server;

/// <summary>Lets one caller per host run stop the listener.</summary>
internal sealed class RpcHostListenerStop
{
    private int _stopped;

    internal void Reset() => Volatile.Write(ref _stopped, 0);

    /// <summary>Claims the stop for a caller that then stops the listener itself.</summary>
    internal bool TryClaim() => Interlocked.Exchange(ref _stopped, 1) == 0;

    /// <summary>Stops the listener unless this run already did. A failed stop can be tried again.</summary>
    internal async Task StopOnceAsync(IServerTransport listener, CancellationToken ct)
    {
        if (!TryClaim())
        {
            return;
        }

        try
        {
            await listener.StopAsync(ct).ConfigureAwait(false);
        }
        catch
        {
            Reset();
            throw;
        }
    }
}
