namespace DotArena.Contracts.Ipc;

/// <summary>
/// Worker-side lifetime helper. A DotArena plugin runs until the host releases the facade's
/// <c>HoldUntilShutdownAsync</c> (a graceful stop) or the hold fails because the connection dropped.
/// </summary>
public static class PluginLifetime
{
    /// <summary>A token that is cancelled when <paramref name="hold"/> completes or fails.</summary>
    public static CancellationTokenSource UntilShutdown(Func<CancellationToken, ValueTask> hold)
    {
        ArgumentNullException.ThrowIfNull(hold);
        var cts = new CancellationTokenSource();
        _ = WatchAsync(hold, cts);
        return cts;
    }

    private static async Task WatchAsync(Func<CancellationToken, ValueTask> hold, CancellationTokenSource cts)
    {
        try
        {
            await hold(cts.Token).ConfigureAwait(false);
            await Console.Error.WriteLineAsync("worker stopping: the hold ended").ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // A dropped connection fails the hold; either way the worker should stop. Say why on stderr, which the
            // host logs: a worker that ends without a word looks the same as one the operator stopped.
            await Console.Error.WriteLineAsync("worker stopping: " + ex.GetType().Name + ": " + ex.Message).ConfigureAwait(false);
        }

        try
        {
            await cts.CancelAsync().ConfigureAwait(false);
        }
        catch (ObjectDisposedException)
        {
            // The worker already finished on its own.
        }
    }
}
