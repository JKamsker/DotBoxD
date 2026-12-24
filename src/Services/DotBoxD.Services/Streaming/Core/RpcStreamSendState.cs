using DotBoxD.Services.Diagnostics;
using DotBoxD.Services.Peer;

namespace DotBoxD.Services.Streaming.Core;

internal sealed class RpcStreamSendState : IDisposable
{
    private const int TerminalPending = 0;
    private const int TerminalRemoteCanceled = 1;
    private const int TerminalSettled = 2;
    private const int TerminalMissing = 3;

    private readonly CancellationTokenSource _cts;
    private readonly CancellationToken _token;
    private readonly RpcGrantExpiry? _grantExpiry;
    // Never disposed. A pump waiting here is woken by cancellation, and it finishes that wait on another thread.
    // Disposing the semaphore in between drops the waiter from its list, and SemaphoreSlim then waits for a release
    // that can no longer come: the pump would hang, never send its terminal frame, and leave the remote side's
    // tombstone for the stream in place. The semaphore owns no handle (AvailableWaitHandle is never used).
    private readonly SemaphoreSlim _credits = new(0);
    private int _availableCredits;
    private int _disposed;
    private int _cancelsInFlight;
    private int _sourceRetired;
    private int _sourceDisposed;
    private int _removalClaimed;
    private int _terminalState;

    public RpcStreamSendState(int streamId, CancellationToken ownerToken, RpcGrantExpiry? grantExpiry = null)
    {
        StreamId = streamId;
        _cts = CancellationTokenSource.CreateLinkedTokenSource(ownerToken);
        _token = _cts.Token;
        _grantExpiry = grantExpiry;
    }

    public int StreamId { get; }

    public CancellationToken Token => _token;

    // The handler's token can end the source just before this stream's linked token follows, so an expiry counts at once.
    public bool IsCancellationRequested => _token.IsCancellationRequested || GrantExpired;

    /// <summary>The token for frame writes (see <see cref="RpcGrantExpiry.WriteToken"/>).</summary>
    public CancellationToken WriteToken => _grantExpiry?.WriteToken ?? _token;

    /// <summary>Whether cancelling the stream leaves the frame write it already started alone.</summary>
    internal bool FinishesStartedWrites => _grantExpiry is not null;

    /// <summary>Whether grant expiry ended the stream while the remote side still waits for a terminal frame.</summary>
    internal bool OwesGrantExpiredError => GrantExpired && !IsRemoteCanceled;

    private bool GrantExpired => _grantExpiry is { CancelledRequest: true };

    public async Task WaitForCreditAsync(CancellationToken ct)
    {
        if (Volatile.Read(ref _disposed) != 0)
        {
            throw new ObjectDisposedException(nameof(RpcStreamSendState));
        }

        // A wait without a token of its own still ends with the stream: disposal cancels the stream's token, and the
        // semaphore itself is never disposed (see _credits), so nothing else would wake it.
        await _credits.WaitAsync(ct.CanBeCanceled ? ct : _token).ConfigureAwait(false);
        Interlocked.Decrement(ref _availableCredits);
    }

    public bool AddCredit(int count)
    {
        if (count <= 0)
        {
            return true;
        }

        if (Volatile.Read(ref _disposed) != 0)
        {
            return true;
        }

        if (!TryReserveCredits(count))
        {
            return false;
        }

        try
        {
            _credits.Release(count);
        }
        catch (ObjectDisposedException)
        {
        }

        return true;
    }

    private bool TryReserveCredits(int count)
    {
        if (count > RpcStreamManager.WindowSize)
        {
            return false;
        }

        while (true)
        {
            var current = Volatile.Read(ref _availableCredits);
            if (current > RpcStreamManager.WindowSize - count)
            {
                return false;
            }

            if (Interlocked.CompareExchange(ref _availableCredits, current + count, current) == current)
            {
                return true;
            }
        }
    }

    // The receiver keeps a tombstone after it sends StreamCancel until a terminal frame arrives,
    // so a remotely canceled stream must still end with exactly one terminal frame.
    internal bool IsRemoteCanceled => Volatile.Read(ref _terminalState) == TerminalRemoteCanceled;

    /// <summary>
    /// Records a remote StreamCancel. Returns <see langword="true"/> when the pump already ended
    /// without a terminal frame, so the caller must send the acknowledgement itself.
    /// </summary>
    internal bool MarkRemoteCanceled() =>
        Interlocked.CompareExchange(ref _terminalState, TerminalRemoteCanceled, TerminalPending) != TerminalPending &&
        Interlocked.CompareExchange(ref _terminalState, TerminalSettled, TerminalMissing) == TerminalMissing;

    /// <summary>
    /// Records that the pump stopped. Returns <see langword="true"/> when a remote cancel arrived and
    /// no terminal frame was sent, so the pump must send the acknowledgement.
    /// </summary>
    internal bool CompletePump(bool terminalSent)
    {
        var next = terminalSent ? TerminalSettled : TerminalMissing;
        if (Interlocked.CompareExchange(ref _terminalState, next, TerminalPending) == TerminalPending)
        {
            return false;
        }

        Volatile.Write(ref _terminalState, TerminalSettled);
        return !terminalSent;
    }

    internal bool TryClaimRemoval() => Interlocked.Exchange(ref _removalClaimed, 1) == 0;

    // The token source is canceled from several places (the remote side's cancel on a background thread, the
    // owner's dispose) and must not be disposed while a cancel is still running its callbacks: a
    // CancellationTokenSource disposed at that moment drops the callbacks it had not started, including the one
    // that wakes a pump waiting for credit. So cancels are counted, and the source is disposed by whoever finishes
    // last. A cancel that arrives after the source was retired is skipped; whoever retired it canceled it first
    // or no longer needs to.
    public void Cancel()
    {
        Interlocked.Increment(ref _cancelsInFlight);
        try
        {
            if (Volatile.Read(ref _sourceRetired) == 0)
            {
                _cts.Cancel();
            }
        }
        catch (ObjectDisposedException)
        {
        }
        catch (Exception ex)
        {
            RpcDiagnostics.Report("Outbound stream cancellation callback failed", ex);
        }
        finally
        {
            if (Interlocked.Decrement(ref _cancelsInFlight) == 0 && Volatile.Read(ref _sourceRetired) != 0)
            {
                DisposeSource();
            }
        }
    }

    // Remote cancellation runs from frame processing. Registrations can block while awaiting a
    // response, so execute them independently of the worker that must process that response.
    public void CancelInBackground() =>
        _ = Task.Factory.StartNew(Cancel, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        Cancel();
        RetireSource();
    }

    // Peer teardown must not let a caller's cancellation callback block its own completion.
    public void DisposeInBackground() =>
        _ = Task.Factory.StartNew(Dispose, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);

    public void DisposeAfterCompletion()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        RetireSource();
    }

    // The exchange and the increment in Cancel are full barriers, so of a retire and a cancel racing each other at
    // least one sees the other: the cancel is skipped, or the retire leaves the disposal to it.
    private void RetireSource()
    {
        Interlocked.Exchange(ref _sourceRetired, 1);
        if (Volatile.Read(ref _cancelsInFlight) == 0)
        {
            DisposeSource();
        }
    }

    private void DisposeSource()
    {
        if (Interlocked.Exchange(ref _sourceDisposed, 1) == 0)
        {
            _cts.Dispose();
        }
    }

    // A canceled wait can abandon a terminal send that still completes. After a remote cancel or a
    // grant expiry, observe its real outcome so the stream does not get a second terminal frame.
    internal ValueTask<bool> WasTerminalSentAsync(Task? terminal)
    {
        if (terminal is null)
        {
            return new ValueTask<bool>(false);
        }

        if (terminal.IsCompleted || !(IsRemoteCanceled || GrantExpired))
        {
            return new ValueTask<bool>(terminal.IsCompletedSuccessfully);
        }

        return WaitForSendAsync(terminal);

        static async ValueTask<bool> WaitForSendAsync(Task send)
        {
            try
            {
                await send.ConfigureAwait(false);
                return true;
            }
            catch
            {
                return false;
            }
        }
    }
}
