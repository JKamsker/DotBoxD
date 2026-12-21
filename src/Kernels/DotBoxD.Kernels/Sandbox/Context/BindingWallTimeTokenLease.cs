using DotBoxD.Kernels.Sandbox.Values;

namespace DotBoxD.Kernels.Sandbox;

/// <summary>
/// One binding call's view of the run's shared wall-time deadline source, which the context also cancels when
/// the run token is cancelled (linked once per context generation, not per call).
/// </summary>
internal readonly struct BindingWallTimeTokenLease : IDisposable
{
    private readonly SharedWallTimeTokenSource? _source;

    public BindingWallTimeTokenLease(SharedWallTimeTokenSource source)
    {
        _source = source;
    }

    public CancellationToken Token => _source?.Token ?? default;

    public bool IsCancellationRequested => _source?.IsCancellationRequested == true;

    // The source and its link to the run token belong to the context generation, not to one call.
    public void Dispose()
    {
    }
}
