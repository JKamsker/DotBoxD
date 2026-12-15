using DotBoxD.Capabilities;
using DotBoxD.Hosting.Capabilities;

namespace DotBoxD.Hosting.Http;

/// <summary>
/// Default host implementation that composes the restricted HTTP and storage brokers. Both share one
/// <see cref="CapabilityOperationAdmission"/>, so <see cref="CapabilityResourceLimits.MaxConcurrentOperations"/>
/// bounds a plugin's HTTP and storage operations together.
/// </summary>
public sealed class CapabilityBroker : ICapabilityBroker, IDisposable
{
    private readonly CapabilityHttpBroker _http;
    private readonly CapabilityStorageBroker _storage;
    private readonly CapabilityOperationAdmission _admission = new();
    private int _disposed;

    public CapabilityBroker(
        SafeInMemoryHttpMessageInvoker? httpInvoker = null,
        ICapabilityAuditSink? audit = null)
        : this(httpInvoker, audit, roots: null)
    {
    }

    /// <summary>Creates a broker that binds storage roots in <paramref name="roots"/> instead of the shared registry.</summary>
    public CapabilityBroker(
        SafeInMemoryHttpMessageInvoker? httpInvoker,
        ICapabilityAuditSink? audit,
        CapabilityStorageRootRegistry? roots)
    {
        _http = new CapabilityHttpBroker(httpInvoker, audit, _admission);
        _storage = new CapabilityStorageBroker(audit, _admission, roots);
    }

    public ValueTask<CapabilityHttpResponse> GetHttpAsync(
        CapabilityBrokerContext context,
        Uri uri,
        CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        return _http.GetAsync(context, uri, cancellationToken);
    }

    public ValueTask<byte[]> ReadFileAsync(
        CapabilityBrokerContext context,
        string path,
        CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        return _storage.ReadAsync(context, path, cancellationToken);
    }

    public ValueTask WriteFileAsync(
        CapabilityBrokerContext context,
        string path,
        ReadOnlyMemory<byte> contents,
        CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        return _storage.WriteAsync(context, path, contents, cancellationToken);
    }

    /// <summary>Removes stale temporary files from the policy's writable roots; see <see cref="CapabilityStorageBroker.ReconcileAsync"/>.</summary>
    public ValueTask<CapabilityStorageReconcileResult> ReconcileStorageAsync(
        CapabilityBrokerContext context,
        CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        return _storage.ReconcileAsync(context, cancellationToken);
    }

    public CapabilityUsage GetUsage(PluginIdentity identity)
    {
        ArgumentNullException.ThrowIfNull(identity);
        var http = _http.GetUsage(identity);
        var storage = _storage.GetUsage(identity);
        return new CapabilityUsage(
            checked(http.BytesRead + storage.BytesRead),
            checked(http.BytesWritten + storage.BytesWritten),
            storage.StoredBytes,
            storage.StoredFiles,
            _admission.GetActiveOperations(identity.Id));
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 0)
        {
            _http.Dispose();
            _storage.Dispose();
        }
    }

    private void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
    }
}
