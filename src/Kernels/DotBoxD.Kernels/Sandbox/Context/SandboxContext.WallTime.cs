using DotBoxD.Kernels.Sandbox.Values;

namespace DotBoxD.Kernels.Sandbox;

public sealed partial class SandboxContext : IDisposable
{
    private SharedWallTimeTokenSource? _sharedWallTimeToken;

    internal BindingWallTimeTokenLease CreateBindingWallTimeToken()
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        CancellationToken.ThrowIfCancellationRequested();
        Budget.CheckDeadline();
        return new BindingWallTimeTokenLease(GetOrCreateSharedWallTimeToken());
    }

    public CancellationTokenSource CreateWallTimeToken()
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        var remaining = Budget.RemainingWallTime();
        var timeout = CancellationToken.CanBeCanceled
            ? CancellationTokenSource.CreateLinkedTokenSource(CancellationToken)
            : new CancellationTokenSource();
        timeout.CancelAfter(remaining);
        return timeout;
    }

    internal void ReleaseExecutionResources()
    {
        ClearCompiledReturnValidation();
        _bindingSlots = null;
        Interlocked.Exchange(ref _sharedWallTimeToken, null)?.Dispose();
    }

    private SharedWallTimeTokenSource GetOrCreateSharedWallTimeToken()
    {
        var shared = Volatile.Read(ref _sharedWallTimeToken);
        if (shared is not null)
        {
            return shared;
        }

        var created = new SharedWallTimeTokenSource();
        created.ArmDeadline(Budget.RemainingWallTime());
        shared = Interlocked.CompareExchange(ref _sharedWallTimeToken, created, null);
        if (shared is not null)
        {
            created.Dispose();
            return shared;
        }

        // Linked once per context generation, not around every binding call; the source owns the registration.
        created.LinkRunCancellation(CancellationToken);
        return created;
    }
}
