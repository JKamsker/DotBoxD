using System.Collections.Concurrent;
using DotBoxD.Kernels.Runtime;
using DotBoxD.Capabilities;

namespace DotBoxD.Hosting.Capabilities;

public sealed class CapabilityStorageBroker : IDisposable
{
    private readonly ICapabilityAuditSink? _defaultAudit;
    // Quota calculation and commit are one operation across broker instances in this process.
    private static readonly ConcurrentDictionary<string, SemaphoreSlim> WriteLocks = new(PathComparer);
    private readonly Dictionary<string, CapabilityUsage> _usage = new(StringComparer.Ordinal);
    private readonly object _limitsGate = new();

    public CapabilityStorageBroker(ICapabilityAuditSink? defaultAudit) => _defaultAudit = defaultAudit;

    public async ValueTask<byte[]> ReadAsync(CapabilityBrokerContext context, string path, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var started = DateTimeOffset.UtcNow;
        var correlationId = Guid.NewGuid();
        using var operationCancellation = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken,
            context.Session.RevocationToken, context.Policy.RevocationToken);
        operationCancellation.CancelAfter(context.Limits.EffectiveOperationTimeout);
        var operationToken = operationCancellation.Token;
        var allowed = false;
        var reason = "denied";
        var bytes = 0L;
        var gateAcquired = false;
        try
        {
            var resolved = ResolvePath(context, path, "file.read", "read");
            Acquire(context);
            gateAcquired = true;
            using var directory = PinDirectory(ref resolved);
            using var stream = SafeFileNoFollow.OpenRead(resolved);
            var length = stream.Length;
            if (length > context.Limits.MaxBytesRead || length > Array.MaxLength)
            {
                throw new CapabilityStorageException("File exceeds the configured byte limit.");
            }

            var result = new byte[checked((int)length)];
            await stream.ReadExactlyAsync(result.AsMemory(), operationToken).ConfigureAwait(false);
            operationToken.ThrowIfCancellationRequested();
            bytes = result.LongLength;
            RecordUsage(context.Session.Identity.Id, bytesRead: bytes, bytesWritten: 0);
            allowed = true;
            reason = "granted";
            return result;
        }
        catch (Exception ex) when (ex is OperationCanceledException or CapabilityStorageException)
        {
            reason = ex is OperationCanceledException ? "cancelled or timed out" : ex.Message;
            throw;
        }
        finally
        {
            if (gateAcquired)
            {
                RecordActive(context.Session.Identity.Id, -1);
            }
            Audit(context, correlationId, started, "file.read", allowed, reason, bytes, 0);
        }
    }

    public async ValueTask WriteAsync(CapabilityBrokerContext context, string path, ReadOnlyMemory<byte> contents, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var started = DateTimeOffset.UtcNow;
        var correlationId = Guid.NewGuid();
        using var operationCancellation = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken,
            context.Session.RevocationToken, context.Policy.RevocationToken);
        operationCancellation.CancelAfter(context.Limits.EffectiveOperationTimeout);
        var operationToken = operationCancellation.Token;
        var allowed = false;
        var reason = "denied";
        var gateAcquired = false;
        try
        {
            var resolved = ResolvePath(context, path, "file.write", "write");
            if (contents.Length > context.Limits.MaxBytesWritten)
            {
                throw new CapabilityStorageException("File exceeds the configured byte limit.");
            }

            Acquire(context);
            gateAcquired = true;
            var quotaScope = CapabilityStorageQuota.GetQuotaScope(context, resolved);
            var writeLock = WriteLocks.GetOrAdd(quotaScope, static _ => new SemaphoreSlim(1, 1));
            await writeLock.WaitAsync(operationToken).ConfigureAwait(false);
            try
            {
                using var directory = PinDirectory(ref resolved);
                var stored = CapabilityStorageQuota.Ensure(context, resolved, contents.Length, quotaScope, operationToken);
                var temporary = Path.Combine(Path.GetDirectoryName(resolved)!, Path.GetRandomFileName());
                var stream = SafeFileNoFollow.CreateNewWrite(temporary);
                try
                {
                    using (stream)
                    {
                        await stream.WriteAsync(contents, operationToken).ConfigureAwait(false);
                    }
                    operationToken.ThrowIfCancellationRequested();
                    File.Move(temporary, resolved, overwrite: true);
                }
                finally
                {
                    TryDelete(temporary);
                }

                allowed = true;
                reason = "granted";
                RecordUsage(context.Session.Identity.Id, 0, contents.Length, stored.StoredBytes, stored.StoredFiles);
            }
            finally
            {
                writeLock.Release();
            }
        }
        catch (Exception ex) when (ex is OperationCanceledException or CapabilityStorageException)
        {
            reason = ex is OperationCanceledException ? "cancelled or timed out" : ex.Message;
            throw;
        }
        finally
        {
            if (gateAcquired)
            {
                RecordActive(context.Session.Identity.Id, -1);
            }
            Audit(context, correlationId, started, "file.write", allowed, reason, 0, allowed ? contents.Length : 0);
        }
    }

    public void Dispose()
    {
        lock (_limitsGate)
        {
            _usage.Clear();
        }
    }

    public CapabilityUsage GetUsage(PluginIdentity identity)
    {
        ArgumentNullException.ThrowIfNull(identity);
        lock (_limitsGate)
        {
            return _usage.TryGetValue(identity.Id, out var usage) ? usage : new CapabilityUsage();
        }
    }

    private static string ResolvePath(CapabilityBrokerContext context, string path, string capability, string action)
    {
        var fullPath = Path.GetFullPath(path);
        var root = Path.GetDirectoryName(fullPath);
        if (root is null || !CapabilityAuthorizer.AuthorizeRequested(context.Policy, context.Session, capability).Allowed ||
            !context.Policy.Grants.Any(grant => CoversFile(grant, capability, fullPath, action)) ||
            !Directory.Exists(root) || CapabilityStorageQuota.HasReparsePoint(fullPath))
        {
            throw new CapabilityStorageException("Storage path is not authorized.");
        }

        return fullPath;
    }

    private static bool CoversFile(DotBoxD.Capabilities.CapabilityGrant grant, string capability, string path, string action)
    {
        if (!string.Equals(grant.Id, capability, StringComparison.Ordinal) || !grant.IsActive(DateTimeOffset.UtcNow))
        {
            return false;
        }

        // Grant patterns use a slash even on hosts whose native path separator is a backslash.
        // Normalize both values before comparing so a root grant covers descendants as well as
        // direct children. The path resolver still rejects traversal and reparse points.
        var normalizedPath = NormalizePath(path);
        var normalizedResource = NormalizePath(grant.Resource);
        if (normalizedResource.EndsWith("/*", StringComparison.Ordinal))
        {
            var prefix = normalizedResource[..^1];
            return normalizedPath.StartsWith(prefix, PathComparison) &&
                   AllowsAction(grant, action);
        }

        return string.Equals(normalizedResource, normalizedPath, PathComparison) &&
               AllowsAction(grant, action);
    }

    private static bool AllowsAction(DotBoxD.Capabilities.CapabilityGrant grant, string action)
        => grant.Actions.Contains("*", StringComparer.Ordinal) || grant.Actions.Contains(action, StringComparer.Ordinal);

    private static string NormalizePath(string path)
        => path.Replace(Path.DirectorySeparatorChar, '/').Replace(Path.AltDirectorySeparatorChar, '/');

    private static StringComparison PathComparison =>
        OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    private static StringComparer PathComparer =>
        OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    private static IDisposable PinDirectory(ref string path)
    {
        if (OperatingSystem.IsWindows())
        {
            return WindowsStorageDirectory.Pin(Path.GetDirectoryName(path)!);
        }
        if (!OperatingSystem.IsLinux())
        {
            throw new PlatformNotSupportedException("Broker storage requires directory pinning on Windows or Linux.");
        }

        var directory = SafeFileNoFollow.PinLinuxDirectory(Path.GetDirectoryName(path)!);
        path = $"/proc/self/fd/{directory.DangerousGetHandle()}/{Path.GetFileName(path)}";
        return directory;
    }

    private void Acquire(CapabilityBrokerContext context)
    {
        lock (_limitsGate)
        {
            var id = context.Session.Identity.Id;
            if (_usage.TryGetValue(id, out var current) && current.ActiveOperations >= context.Limits.MaxConcurrentOperations)
            {
                throw new CapabilityStorageException("Storage operation concurrency limit was exceeded.");
            }
            RecordActive(id, 1);
        }
    }

    private void RecordUsage(
        string pluginId,
        long bytesRead,
        long bytesWritten,
        long? storedBytes = null,
        int? storedFiles = null)
    {
        lock (_limitsGate)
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

    private void RecordActive(string pluginId, int delta)
    {
        lock (_limitsGate)
        {
            var current = _usage.TryGetValue(pluginId, out var usage) ? usage : new CapabilityUsage();
            _usage[pluginId] = current with { ActiveOperations = checked(current.ActiveOperations + delta) };
        }
    }

    private void Audit(CapabilityBrokerContext context, Guid correlationId, DateTimeOffset started, string operation,
        bool allowed, string reason, long bytesRead, long bytesWritten)
        => (context.Audit ?? _defaultAudit ?? NullCapabilityAuditSink.Instance).Record(new CapabilityAuditEvent(
            started, correlationId, context.Session.Identity, context.Session.PolicyVersion,
            operation, "[private]", allowed, reason, bytesRead, bytesWritten,
            DateTimeOffset.UtcNow - started));

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (IOException)
        {
            // A failed cleanup still counts toward the next quota check.
        }
        catch (UnauthorizedAccessException)
        {
            // The host may have withdrawn access to the private directory.
        }
    }

}
