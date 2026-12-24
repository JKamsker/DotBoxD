using System.Collections.Concurrent;
using DotBoxD.Capabilities;
using DotBoxD.Hosting.Capabilities.Storage;
using DotBoxD.Kernels.Runtime.PinnedFiles;

namespace DotBoxD.Hosting.Capabilities;

/// <summary>
/// Brokered access to plugin-private storage. Paths are authorized with the shared file matcher,
/// validated segment by segment, bound to the plugin's registered private roots and accessed through
/// pinned directory handles without following links.
/// </summary>
public sealed class CapabilityStorageBroker : IDisposable
{
    // Quota calculation and commit are one operation across broker instances in this process.
    private static readonly ConcurrentDictionary<string, SemaphoreSlim> WriteLocks =
        new(StringComparer.FromComparison(CapabilityResourcePaths.PathComparison));

    private readonly ICapabilityAuditSink? _defaultAudit;
    private readonly CapabilityOperationAdmission _admission;
    private readonly CapabilityStorageRootRegistry _roots;
    private readonly Dictionary<string, CapabilityUsage> _usage = new(StringComparer.Ordinal);
    private readonly object _usageGate = new();
    private int _disposed;

    public CapabilityStorageBroker(ICapabilityAuditSink? defaultAudit)
        : this(defaultAudit, admission: null, roots: null)
    {
    }

    /// <summary>Creates a storage broker with explicit admission and private-root registry.</summary>
    /// <param name="defaultAudit">Sink used when a context has none.</param>
    /// <param name="admission">Concurrency admission, shared with other brokers to bound them together.</param>
    /// <param name="roots">Private root registry; defaults to <see cref="CapabilityStorageRootRegistry.Shared"/>.</param>
    public CapabilityStorageBroker(
        ICapabilityAuditSink? defaultAudit,
        CapabilityOperationAdmission? admission,
        CapabilityStorageRootRegistry? roots)
    {
        _defaultAudit = defaultAudit;
        _admission = admission ?? new CapabilityOperationAdmission();
        _roots = roots ?? CapabilityStorageRootRegistry.Shared;
    }

    public ValueTask<byte[]> ReadAsync(CapabilityBrokerContext context, string path, CancellationToken cancellationToken)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(context);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        return RunAsync(context, "file.read", cancellationToken, (operation, token) => ReadCoreAsync(context, path, operation, token));
    }

    public async ValueTask WriteAsync(CapabilityBrokerContext context, string path, ReadOnlyMemory<byte> contents, CancellationToken cancellationToken)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(context);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        await RunAsync(context, "file.write", cancellationToken, async (operation, token) =>
        {
            await WriteCoreAsync(context, path, contents, operation, token).ConfigureAwait(false);
            return true;
        }).ConfigureAwait(false);
    }

    /// <summary>
    /// Removes temporary files left by interrupted writes from every writable directory grant root of
    /// the context's policy and recomputes stored usage. Each root is processed under its writer lock,
    /// so no write is in flight there in this process. Only one broker process may own a root.
    /// </summary>
    public async ValueTask<CapabilityStorageReconcileResult> ReconcileAsync(
        CapabilityBrokerContext context, CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(context);
        var result = new CapabilityStorageReconcileResult(0, 0, 0);
        var roots = CapabilityStorageRoots.GetWritableRoots(context.Policy);
        var authorizedRoots = new List<string>(roots.Count);
        CapabilityStorageException? denied = null;
        foreach (var root in roots)
        {
            if (Directory.Exists(root))
            {
                try
                {
                    CapabilityStorageRoots.EnsureWritable(context, root);
                    authorizedRoots.Add(root);
                }
                catch (CapabilityStorageException ex)
                {
                    denied ??= ex;
                }
            }
        }

        if (authorizedRoots.Count == 0 && denied is not null)
        {
            throw denied;
        }

        foreach (var root in authorizedRoots)
        {
            if (!Directory.Exists(root))
            {
                continue;
            }

            var canonical = CapabilityStorageRoots.Claim(_roots, context, root);
            var writeLock = WriteLocks.GetOrAdd(canonical, static _ => new SemaphoreSlim(1, 1));
            await writeLock.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                // Recheck after waiting: the grant may expire or be revoked while another
                // reconciliation or write holds the lock.
                try
                {
                    CapabilityStorageRoots.EnsureWritable(context, root);
                }
                catch (CapabilityStorageException)
                {
                    continue;
                }
                using var scope = PinnedDirectory.Pin(root);
                EnsureSameRoot(scope, canonical);
                var measured = CapabilityStorageQuota.Measure(scope, int.MaxValue, cancellationToken, removeTemporaries: true);
                result = new CapabilityStorageReconcileResult(
                    checked(result.RemovedTemporaryFiles + measured.Removed),
                    checked(result.StoredBytes + measured.Bytes),
                    checked(result.StoredFiles + measured.Files));
            }
            finally
            {
                writeLock.Release();
            }
        }

        RecordUsage(context.Session.Identity.Id, 0, 0, result.StoredBytes, result.StoredFiles);
        return result;
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 0)
        {
            lock (_usageGate)
            {
                _usage.Clear();
            }
        }
    }

    public CapabilityUsage GetUsage(PluginIdentity identity)
    {
        ArgumentNullException.ThrowIfNull(identity);
        lock (_usageGate)
        {
            var usage = _usage.TryGetValue(identity.Id, out var current) ? current : new CapabilityUsage();
            return usage with { ActiveOperations = _admission.GetActiveOperations(identity.Id) };
        }
    }

    private async ValueTask<byte[]> ReadCoreAsync(
        CapabilityBrokerContext context, string path, StorageOperation operation, CancellationToken token)
    {
        var resolved = CapabilityStoragePathResolver.Resolve(context, path, "file.read", "read");
        operation.Admit();
        var claimedRoot = CapabilityStorageRoots.ClaimGrantRoot(_roots, context, resolved);
        // Expiry and revocation are checked again immediately before the file is used.
        resolved = CapabilityStoragePathResolver.Resolve(context, path, "file.read", "read");
        using var directory = PinnedDirectory.Pin(resolved.Directory);
        CapabilityStorageRoots.EnsureOwned(_roots, context, directory, claimedRoot, write: false);
        CapabilityStorageRoots.BeforeLeafAccess(resolved.Directory);
        // The grant may expire while the pinned directory is waiting to access its leaf.
        _ = CapabilityStoragePathResolver.Resolve(context, path, "file.read", "read");
        CapabilityStorageRoots.RecordLeafAccessForTests("read.open");
        _ = CapabilityStoragePathResolver.Resolve(context, path, "file.read", "read");
        using var handle = directory.OpenRead(resolved.Leaf);
        var length = RandomAccess.GetLength(handle);
        if (length > context.Limits.MaxBytesRead || length > Array.MaxLength)
        {
            throw new CapabilityStorageException("File exceeds the configured byte limit.");
        }

        var result = new byte[checked((int)length)];
        var offset = 0;
        while (offset < result.Length)
        {
            var read = await RandomAccess.ReadAsync(handle, result.AsMemory(offset), offset, token).ConfigureAwait(false);
            offset += read > 0 ? read : throw new IOException("Storage file changed while it was read.");
        }

        token.ThrowIfCancellationRequested();
        // Do not return data from a read that completed after its grant expired.
        _ = CapabilityStoragePathResolver.Resolve(context, path, "file.read", "read");
        operation.BytesRead = result.LongLength;
        RecordUsage(context.Session.Identity.Id, result.LongLength, 0);
        return result;
    }

    private async ValueTask WriteCoreAsync(
        CapabilityBrokerContext context, string path, ReadOnlyMemory<byte> contents, StorageOperation operation, CancellationToken token)
    {
        var resolved = CapabilityStoragePathResolver.Resolve(context, path, "file.write", "write");
        if (contents.Length > context.Limits.MaxBytesWritten)
        {
            throw new CapabilityStorageException("File exceeds the configured byte limit.");
        }

        operation.Admit();
        var claimedRoot = CapabilityStorageRoots.ClaimGrantRoot(_roots, context, resolved);
        var (scopePath, scopeIsGrant) = CapabilityStorageQuota.GetQuotaScope(context, resolved);
        var scopeKey = scopeIsGrant ? CapabilityStorageRoots.Claim(_roots, context, scopePath) : CapabilityStorageRoots.Canonicalize(scopePath);
        var writeLock = WriteLocks.GetOrAdd(scopeKey, static _ => new SemaphoreSlim(1, 1));
        await writeLock.WaitAsync(token).ConfigureAwait(false);
        try
        {
            // Expiry and revocation are checked again after the lock wait, immediately before use.
            resolved = CapabilityStoragePathResolver.Resolve(context, path, "file.write", "write");
            using var scope = PinnedDirectory.Pin(scopePath);
            EnsureSameRoot(scope, scopeKey);
            using var directory = PinnedDirectory.Pin(resolved.Directory);
            CapabilityStorageRoots.EnsureOwned(_roots, context, directory, claimedRoot ?? (scopeIsGrant ? scopeKey : null), write: true);
            if (!CapabilityStorageRootRegistry.IsWithinOrEqual(directory.CanonicalPath, scopeKey))
            {
                throw new CapabilityStorageException("Storage path is outside its quota scope.");
            }

            var stored = CapabilityStorageQuota.Ensure(context, scope, directory, resolved.Leaf, contents.Length, token);
            CapabilityStorageRoots.BeforeLeafAccess(resolved.Directory);
            // The grant may expire while the pinned directory is waiting to access its leaf.
            _ = CapabilityStoragePathResolver.Resolve(context, path, "file.write", "write");
            var temporaryName = CapabilityStoragePathResolver.TemporaryPrefix + Guid.NewGuid().ToString("N");
            CapabilityStorageRoots.RecordLeafAccessForTests("write.create-temporary");
            _ = CapabilityStoragePathResolver.Resolve(context, path, "file.write", "write");
            using (var temporary = directory.CreateTemporary(temporaryName))
            {
                var committed = false;
                try
                {
                    CapabilityStorageRoots.RecordLeafAccessForTests("write.contents");
                    _ = CapabilityStoragePathResolver.Resolve(context, path, "file.write", "write");
                    await RandomAccess.WriteAsync(temporary, contents, 0, token).ConfigureAwait(false);
                    token.ThrowIfCancellationRequested();
                    // Reauthorize immediately before committing the write so expiry is observed
                    // as close to the replacement as the filesystem primitive allows.
                    _ = CapabilityStoragePathResolver.Resolve(context, path, "file.write", "write");
                    directory.Replace(temporary, temporaryName, resolved.Leaf);
                    CapabilityStorageRoots.RecordLeafAccessForTests("write.replace");
                    committed = true;
                }
                finally
                {
                    if (!committed)
                    {
                        TryDeleteTemporary(directory, temporary, temporaryName);
                    }
                }
            }

            operation.BytesWritten = contents.Length;
            RecordUsage(context.Session.Identity.Id, 0, contents.Length, stored.StoredBytes, stored.StoredFiles);
        }
        finally
        {
            writeLock.Release();
        }
    }

    private async ValueTask<T> RunAsync<T>(
        CapabilityBrokerContext context,
        string capability,
        CancellationToken cancellationToken,
        Func<StorageOperation, CancellationToken, ValueTask<T>> body)
    {
        var operation = new StorageOperation(_admission, context);
        using var operationCancellation = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken, context.Session.RevocationToken, context.Policy.RevocationToken);
        operationCancellation.CancelAfter(context.Limits.EffectiveOperationTimeout);
        var reason = CapabilityOperationOutcome.Denied;
        try
        {
            var result = await body(operation, operationCancellation.Token).ConfigureAwait(false);
            reason = CapabilityOperationOutcome.Granted;
            return result;
        }
        catch (Exception ex)
        {
            // Links, special files and hard links met by the pinned primitives are storage denials.
            var failure = ex is PinnedPathException pinned ? new CapabilityStorageException(pinned.Message) : ex;
            reason = CapabilityOperationOutcome.Classify(
                failure, context, cancellationToken, static exception => (exception as CapabilityStorageException)?.Message);
            if (!ReferenceEquals(failure, ex))
            {
                throw failure;
            }

            throw;
        }
        finally
        {
            operation.Dispose();
            var allowed = string.Equals(reason, CapabilityOperationOutcome.Granted, StringComparison.Ordinal);
            CapabilityOperationOutcome.Record(context.Audit ?? _defaultAudit ?? NullCapabilityAuditSink.Instance,
                new CapabilityAuditEvent(operation.Started, Guid.NewGuid(), context.Session.Identity, context.Session.PolicyVersion,
                    capability, "[private]", allowed, reason, operation.BytesRead, allowed ? operation.BytesWritten : 0,
                    DateTimeOffset.UtcNow - operation.Started));
        }
    }

    private static void EnsureSameRoot(PinnedDirectory scope, string canonical)
    {
        if (!string.Equals(Path.TrimEndingDirectorySeparator(scope.CanonicalPath), canonical, CapabilityResourcePaths.PathComparison))
        {
            throw new CapabilityStorageException("Storage root changed during the operation.");
        }
    }

    private void RecordUsage(string pluginId, long bytesRead, long bytesWritten, long? storedBytes = null, int? storedFiles = null)
    {
        lock (_usageGate)
        {
            var current = _usage.TryGetValue(pluginId, out var usage) ? usage : new CapabilityUsage();
            _usage[pluginId] = current with
            {
                BytesRead = checked(current.BytesRead + bytesRead),
                BytesWritten = checked(current.BytesWritten + bytesWritten),
                StoredBytes = storedBytes ?? current.StoredBytes,
                StoredFiles = storedFiles ?? current.StoredFiles
            };
        }
    }

    private void ThrowIfDisposed()
        => ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);

    private static void TryDeleteTemporary(PinnedDirectory directory, Microsoft.Win32.SafeHandles.SafeFileHandle temporary, string name)
    {
        try
        {
            directory.DeleteTemporary(temporary, name);
            CapabilityStorageRoots.RecordLeafAccessForTests("write.delete-temporary");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CapabilityStorageException)
        {
            // A leftover temporary file counts toward quota until ReconcileAsync removes it.
        }
    }
}
