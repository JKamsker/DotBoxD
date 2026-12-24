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
    /// so no write under a policy that shares the root is in flight in this process. Only one broker process may own a root.
    /// Like a read or write, it uses one operation slot, is bounded by the operation timeout and is audited
    /// (as <c>file.reconcile</c>). Roots whose write grant expired before the call are skipped; if none is
    /// left, or a grant expires during the call, it is denied. A denial or timeout can follow after some
    /// files were removed; calling it again continues.
    /// </summary>
    public async ValueTask<CapabilityStorageReconcileResult> ReconcileAsync(
        CapabilityBrokerContext context, CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(context);
        return await RunAsync(context, "file.reconcile", cancellationToken, async (operation, token) =>
        {
            operation.Admit();
            var result = await StorageReconciler.ReconcileAsync(_roots, context, token).ConfigureAwait(false);
            RecordUsage(context.Session.Identity.Id, 0, 0, result.StoredBytes, result.StoredFiles);
            return result;
        }).ConfigureAwait(false);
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
        resolved = CapabilityStoragePathResolver.Reauthorize(context, path, "file.read", "read", token);
        using var directory = PinnedDirectory.Pin(resolved.Directory);
        CapabilityStorageRoots.EnsureOwned(_roots, context, directory, claimedRoot, write: false);
        CapabilityStorageRoots.BeforeLeafAccess(resolved.Directory);
        // The grant may expire while the pinned directory is waiting to access its leaf.
        _ = CapabilityStoragePathResolver.Reauthorize(context, path, "file.read", "read", token);
        CapabilityStorageRoots.RecordLeafAccessForTests("read.open");
        _ = CapabilityStoragePathResolver.Reauthorize(context, path, "file.read", "read", token);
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
        CapabilityStorageRoots.RecordLeafAccessForTests("read.completed");
        // Do not return data from a read that completed after its grant expired.
        _ = CapabilityStoragePathResolver.Reauthorize(context, path, "file.read", "read", token);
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
        var lockKeys = StorageWriteGrants.LockScopes(context.Policy, resolved.Directory);
        using (await StorageWriteLocks.AcquireAsync(lockKeys, token).ConfigureAwait(false))
        {
            // Expiry and revocation are checked again after the lock wait, immediately before use.
            resolved = CapabilityStoragePathResolver.Reauthorize(context, path, "file.write", "write", token);
            // Only active grants define the quota, so files beneath an expired broader grant are not charged.
            var activeRoot = StorageWriteGrants.Outermost(context.Policy, resolved.Directory, DateTimeOffset.UtcNow);
            var scopeKey = activeRoot is null
                ? CapabilityStorageRoots.Canonicalize(resolved.Directory)
                : CapabilityStorageRoots.Claim(_roots, context, activeRoot);
            using var scope = PinnedDirectory.Pin(activeRoot ?? resolved.Directory);
            CapabilityStorageRoots.EnsureSameRoot(scope, scopeKey);
            using var directory = PinnedDirectory.Pin(resolved.Directory);
            CapabilityStorageRoots.EnsureOwned(_roots, context, directory, claimedRoot ?? (activeRoot is null ? null : scopeKey), write: true);
            if (!CapabilityStorageRootRegistry.IsWithinOrEqual(directory.CanonicalPath, scopeKey) ||
                !lockKeys.Contains(scopeKey, StringComparer.FromComparison(CapabilityResourcePaths.PathComparison)))
            {
                throw new CapabilityStorageException("Storage path is outside its quota scope.");
            }

            var stored = CapabilityStorageQuota.Ensure(context, scope, directory, resolved.Leaf, contents.Length, token);
            CapabilityStorageRoots.BeforeLeafAccess(resolved.Directory);
            // The grant may expire while the pinned directory is waiting to access its leaf.
            _ = CapabilityStoragePathResolver.Reauthorize(context, path, "file.write", "write", token);
            var temporaryName = CapabilityStoragePathResolver.TemporaryPrefix + Guid.NewGuid().ToString("N");
            CapabilityStorageRoots.RecordLeafAccessForTests("write.create-temporary");
            _ = CapabilityStoragePathResolver.Reauthorize(context, path, "file.write", "write", token);
            using (var temporary = directory.CreateTemporary(temporaryName))
            {
                var committed = false;
                try
                {
                    CapabilityStorageRoots.RecordLeafAccessForTests("write.contents");
                    _ = CapabilityStoragePathResolver.Reauthorize(context, path, "file.write", "write", token);
                    await RandomAccess.WriteAsync(temporary, contents, 0, token).ConfigureAwait(false);
                    token.ThrowIfCancellationRequested();
                    CapabilityStorageRoots.RecordLeafAccessForTests("write.written");
                    // Reauthorize immediately before committing the write so expiry is observed
                    // as close to the replacement as the filesystem primitive allows.
                    _ = CapabilityStoragePathResolver.Reauthorize(context, path, "file.write", "write", token);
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
