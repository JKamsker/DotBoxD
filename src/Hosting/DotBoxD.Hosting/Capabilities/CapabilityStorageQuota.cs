using DotBoxD.Capabilities;

namespace DotBoxD.Hosting.Capabilities;

internal static class CapabilityStorageQuota
{
    public static (long StoredBytes, int StoredFiles) Ensure(
        CapabilityBrokerContext context,
        string path,
        int incomingBytes,
        string scope,
        CancellationToken cancellationToken)
    {
        if (context.Limits.MaxStoredBytes < 0 || context.Limits.MaxStoredFiles < 1)
        {
            throw new CapabilityStorageException("Storage quota configuration is invalid.");
        }

        var stored = EnumerateStored(context, scope, cancellationToken);

        var exists = File.Exists(path);
        var existingBytes = exists ? new FileInfo(path).Length : 0;
        if (!exists && stored.Files >= context.Limits.MaxStoredFiles)
        {
            throw new CapabilityStorageException("Storage file-count quota was exceeded.");
        }

        var nextBytes = checked(stored.Bytes - existingBytes + incomingBytes);
        if (nextBytes > context.Limits.MaxStoredBytes)
        {
            throw new CapabilityStorageException("Storage byte quota was exceeded.");
        }

        return (nextBytes, stored.Files + (exists ? 0 : 1));
    }

    internal static string GetQuotaScope(CapabilityBrokerContext context, string path)
    {
        var normalizedPath = NormalizePath(path);
        var scope = Path.GetDirectoryName(path)!;
        // A narrower grant must not create another quota or writer lock inside a granted root.
        var selectedLength = int.MaxValue;
        foreach (var grant in context.Policy.Grants)
        {
            var resource = NormalizePath(grant.Resource);
            if (!string.Equals(grant.Id, "file.write", StringComparison.Ordinal) ||
                !resource.EndsWith("/*", StringComparison.Ordinal) ||
                !grant.IsActive(DateTimeOffset.UtcNow) ||
                !(grant.Actions.Contains("write") || grant.Actions.Contains("*")))
            {
                continue;
            }

            var normalizedRoot = resource[..^1];
            if (normalizedPath.StartsWith(normalizedRoot, PathComparison) &&
                normalizedRoot.Length < selectedLength)
            {
                scope = Path.TrimEndingDirectorySeparator(Path.GetFullPath(grant.Resource[..^1]));
                selectedLength = normalizedRoot.Length;
            }
        }

        return scope;
    }

    private static (long Bytes, int Files) EnumerateStored(
        CapabilityBrokerContext context, string scope, CancellationToken cancellationToken)
    {
        if (!Directory.Exists(scope))
        {
            throw new CapabilityStorageException("Storage quota scope is unavailable.");
        }

        long bytes = 0;
        var files = 0;
        var pending = new Stack<string>();
        pending.Push(scope);
        while (pending.TryPop(out var directory))
        {
            cancellationToken.ThrowIfCancellationRequested();
            foreach (var entry in Directory.EnumerateFileSystemEntries(directory))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var attributes = File.GetAttributes(entry);
                if ((attributes & FileAttributes.ReparsePoint) != 0)
                {
                    throw new CapabilityStorageException("Storage quota scope contains a reparse point.");
                }

                if ((attributes & FileAttributes.Directory) != 0)
                {
                    pending.Push(entry);
                }
                else
                {
                    ValidateFile(context, entry, ref bytes, ref files);
                }
            }
        }

        return (bytes, files);
    }

    private static void ValidateFile(CapabilityBrokerContext context, string file, ref long bytes, ref int files)
    {
        if ((File.GetAttributes(file) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)
        {
            throw new CapabilityStorageException("Storage quota scope contains a reparse point.");
        }

        files++;
        if (files > context.Limits.MaxStoredFiles)
        {
            throw new CapabilityStorageException("Storage file-count quota was exceeded.");
        }

        bytes = checked(bytes + new FileInfo(file).Length);
    }

    public static bool HasReparsePoint(string path)
    {
        var current = path;
        while (!string.IsNullOrEmpty(current))
        {
            if (File.Exists(current) || Directory.Exists(current))
            {
                var attributes = File.GetAttributes(current);
                if (attributes.HasFlag(FileAttributes.ReparsePoint))
                {
                    return true;
                }
            }

            var parent = Directory.GetParent(current)?.FullName;
            if (string.Equals(parent, current, StringComparison.Ordinal))
            {
                break;
            }

            current = parent!;
        }

        return false;
    }

    private static string NormalizePath(string path)
        => path.Replace(Path.DirectorySeparatorChar, '/').Replace(Path.AltDirectorySeparatorChar, '/');

    private static StringComparison PathComparison =>
        OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

}

internal sealed class CapabilityStorageException(string message) : Exception(message);
