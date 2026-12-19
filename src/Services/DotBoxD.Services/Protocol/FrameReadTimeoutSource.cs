using System.Diagnostics;

namespace DotBoxD.Services.Protocol;

internal sealed class FrameReadTimeoutSource : IDisposable
{
    public static readonly TimeSpan DefaultIdleTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan MinimumArm = TimeSpan.FromMilliseconds(1);

    private CancellationTokenSource? _source;
    private CancellationToken _ownerToken;
    private bool _ownerTokenCanCancel;
    private bool _disposed;
    private int _timeoutArmed;
    private long _phaseDeadline = long.MaxValue;

    public static TimeSpan Resolve(TimeSpan? timeout, string parameterName) =>
        Validate(timeout ?? DefaultIdleTimeout, parameterName);

    public static TimeSpan Resolve(TimeSpan? timeout, TimeSpan defaultTimeout, string parameterName) =>
        Validate(timeout ?? defaultTimeout, parameterName);

    public static TimeSpan Validate(TimeSpan timeout, string parameterName)
    {
        if (timeout == Timeout.InfiniteTimeSpan ||
            (timeout > TimeSpan.Zero && timeout.TotalMilliseconds <= int.MaxValue))
        {
            return timeout;
        }

        throw new ArgumentOutOfRangeException(
            parameterName,
            timeout,
            "Frame read idle timeout must be positive (at most int.MaxValue ms) or Timeout.InfiniteTimeSpan.");
    }

    public ValueTask<int> ReadAsync(
        Stream stream,
        Memory<byte> buffer,
        CancellationToken ownerToken,
        TimeSpan timeout)
        => ReadAsync(stream, buffer, ownerToken, timeout, continuePhase: false);

    /// <summary>
    /// Reads once under the idle timeout. <paramref name="continuePhase"/> keeps the current phase's total
    /// deadline (see <see cref="FrameDeadlineMultiplier"/>) instead of starting a new phase.
    /// </summary>
    public async ValueTask<int> ReadAsync(
        Stream stream,
        Memory<byte> buffer,
        CancellationToken ownerToken,
        TimeSpan timeout,
        bool continuePhase)
    {
        var readToken = continuePhase && _ownerToken.Equals(ownerToken) ? Rearm(timeout) : Start(ownerToken, timeout);
        try
        {
            var bytesRead = await stream.ReadAsync(buffer, readToken).ConfigureAwait(false);
            if (IsTimeoutCancellation(ownerToken))
            {
                throw CreateTimeoutException(timeout);
            }

            return bytesRead;
        }
        catch (OperationCanceledException) when (IsTimeoutCancellation(ownerToken))
        {
            throw CreateTimeoutException(timeout);
        }
        finally
        {
            CancelPendingTimeout();
        }
    }

    // The idle timeout restarts after every chunk, so a sender trickling one byte per idle period could hold a
    // frame buffer (up to the maximum frame size) open forever. Each read phase (length prefix, frame body)
    // therefore also has a total deadline of this many idle timeouts; rearming after progress never extends it.
    internal const int FrameDeadlineMultiplier = 4;

    // Starts a read phase: arms the idle timeout and fixes the phase's total deadline.
    public CancellationToken Start(CancellationToken ownerToken, TimeSpan timeout)
    {
        _phaseDeadline = timeout == Timeout.InfiniteTimeSpan
            ? long.MaxValue
            : Stopwatch.GetTimestamp() + (long)(timeout.TotalSeconds * FrameDeadlineMultiplier * Stopwatch.Frequency);
        return Arm(ownerToken, timeout);
    }

    private CancellationToken Arm(CancellationToken ownerToken, TimeSpan timeout)
    {
        var source = EnsureSource(ownerToken);

        try
        {
            source.CancelAfter(timeout);
            PublishTimeoutState(timeout);
        }
        catch (ObjectDisposedException)
        {
            source = ReplaceSource(ownerToken);
            source.CancelAfter(timeout);
            PublishTimeoutState(timeout);
        }

        return source.Token;
    }

    // Start establishes the frame owner. Reusing it here keeps ReadExactAsync's state machine to one
    // token while still returning a replacement token if the cached source had to be recreated.
    public CancellationToken Rearm(TimeSpan timeout) => Arm(_ownerToken, WithinPhaseDeadline(timeout));

    private TimeSpan WithinPhaseDeadline(TimeSpan timeout)
    {
        var deadline = _phaseDeadline;
        if (timeout == Timeout.InfiniteTimeSpan || deadline == long.MaxValue)
        {
            return timeout;
        }

        var remaining = TimeSpan.FromSeconds((deadline - Stopwatch.GetTimestamp()) / (double)Stopwatch.Frequency);
        return remaining <= MinimumArm ? MinimumArm : remaining < timeout ? remaining : timeout;
    }

    public bool IsTimeoutCancellation(CancellationToken ownerToken)
    {
        var source = _source;
        return source is not null &&
            source.IsCancellationRequested &&
            !ownerToken.IsCancellationRequested;
    }

    public bool IsCurrentOwnerTimeoutCancellation() => IsTimeoutCancellation(_ownerToken);

    public static IOException CreateTimeoutException(TimeSpan timeout) =>
        new($"Inbound frame read stalled for longer than {timeout} with no data, or exceeded its total read deadline " +
            "(possible slow-loris peer).");

    public void CancelPendingTimeout()
    {
        if (Interlocked.Exchange(ref _timeoutArmed, 0) == 0)
        {
            return;
        }

        var source = _source;
        if (source is { IsCancellationRequested: false })
        {
            try
            {
                source.CancelAfter(Timeout.InfiniteTimeSpan);
            }
            catch (ObjectDisposedException)
            {
                // Dispose can race a read finally block that is clearing a pending timeout.
            }
        }
    }

    public void Dispose()
    {
        // The internal wrapper never escapes its owning connection or framer, so its identity is a
        // stable allocation-free lifecycle gate.
        lock (this)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            var source = _source;
            _source = null;
            _ownerToken = default;
            _ownerTokenCanCancel = false;
            Volatile.Write(ref _timeoutArmed, 0);
            source?.Dispose();
        }
    }

    internal void DisposeCurrentSourceForTest() => _source?.Dispose();

    private CancellationTokenSource EnsureSource(CancellationToken ownerToken)
    {
        var source = _source;
        if (source is null ||
            IsDisposed(source) ||
            source.IsCancellationRequested ||
            !MatchesOwner(ownerToken))
        {
            return ReplaceSource(ownerToken);
        }

        return source;
    }

    private CancellationTokenSource ReplaceSource(CancellationToken ownerToken)
    {
        lock (this)
        {
            if (_disposed)
            {
                throw new ObjectDisposedException(nameof(FrameReadTimeoutSource));
            }

            var source = _source;
            if (source is not null &&
                !IsDisposed(source) &&
                !source.IsCancellationRequested &&
                MatchesOwner(ownerToken))
            {
                return source;
            }

            Volatile.Write(ref _timeoutArmed, 0);
            source?.Dispose();
            source = ownerToken.CanBeCanceled
                ? CancellationTokenSource.CreateLinkedTokenSource(ownerToken)
                : new CancellationTokenSource();
            _source = source;
            _ownerToken = ownerToken;
            _ownerTokenCanCancel = ownerToken.CanBeCanceled;
            return source;
        }
    }

    private static bool IsDisposed(CancellationTokenSource source)
    {
        try
        {
            _ = source.Token;
            return false;
        }
        catch (ObjectDisposedException)
        {
            return true;
        }
    }

    private bool MatchesOwner(CancellationToken ownerToken) =>
        _ownerTokenCanCancel == ownerToken.CanBeCanceled &&
        (!_ownerTokenCanCancel || _ownerToken.Equals(ownerToken));

    private void PublishTimeoutState(TimeSpan timeout) =>
        Volatile.Write(
            ref _timeoutArmed,
            timeout == Timeout.InfiniteTimeSpan ? 0 : 1);
}
