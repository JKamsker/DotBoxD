using DotBoxD.Kernels.Bindings;
using DotBoxD.Kernels.Model;
using DotBoxD.Kernels.Sandbox;

namespace DotBoxD.Hosting.Execution.Prepared;

internal sealed class CompiledNoAuditRunState(ExecutionPlan plan)
{
    private string? _cachedEntrypoint;
    private CompiledExecutable _cachedExecutable;
    private Dictionary<string, CompiledExecutable>? _executables;
    private SandboxContext? _context;
    private CancellationToken _contextToken;
    private DotBoxD.Capabilities.CapabilitySession? _contextSession;
    private int _disposed;

    public ResourceMeter Budget { get; } = new(plan.Budget);

    public SandboxContext ContextFor(
        IReadOnlySet<string> allowedBindings,
        CancellationToken cancellationToken,
        DotBoxD.Capabilities.CapabilitySession? capabilitySession = null)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        Budget.ResetForReuse();
        if (_context is not null &&
            _contextToken.Equals(cancellationToken) &&
            Equals(_contextSession, capabilitySession))
        {
            _context.ResetForCompiledNoAuditReuse();
            return _context;
        }

        _context?.Dispose();
        _contextToken = cancellationToken;
        _contextSession = capabilitySession;
        _context = new SandboxContext(
            SandboxRunId.Suppressed,
            plan.Policy,
            Budget,
            plan.Bindings,
            NoopAuditSink.Instance,
            cancellationToken,
            allowedBindings,
            plan.ModuleHash,
            plan.PolicyHash,
            capabilitySession);
        return _context;
    }

    public bool TryGetExecutable(string entrypoint, out CompiledExecutable executable)
    {
        if (StringComparer.Ordinal.Equals(_cachedEntrypoint, entrypoint))
        {
            executable = _cachedExecutable;
            return true;
        }

        if (_executables is not null && _executables.TryGetValue(entrypoint, out executable))
        {
            _cachedEntrypoint = entrypoint;
            _cachedExecutable = executable;
            return true;
        }

        executable = default;
        return false;
    }

    public void StoreExecutable(string entrypoint, CompiledExecutable executable)
    {
        _cachedEntrypoint = entrypoint;
        _cachedExecutable = executable;
        (_executables ??= new Dictionary<string, CompiledExecutable>(StringComparer.Ordinal))[entrypoint] = executable;
    }

    internal void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        _cachedEntrypoint = null;
        _cachedExecutable = default;
        _executables?.Clear();
        _executables = null;
        Interlocked.Exchange(ref _context, null)?.Dispose();
    }
}
