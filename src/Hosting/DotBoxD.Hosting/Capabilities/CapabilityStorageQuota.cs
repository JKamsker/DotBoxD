using DotBoxD.Capabilities;

namespace DotBoxD.Hosting.Capabilities;

internal static class CapabilityStorageQuota
{
    public static (long StoredBytes, int StoredFiles) Ensure(
        CapabilityBrokerContext context,
        string path,
        int incomingBytes)
    {
        if (context.Limits.MaxStoredBytes < 0 || context.Limits.MaxStoredFiles < 1)
        {
            throw new CapabilityStorageException("Storage quota configuration is invalid.");
        }

        var stored = EnumerateStored(context, Path.GetDirectoryName(path)!);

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

    private static (long Bytes, int Files) EnumerateStored(CapabilityBrokerContext context, string scope)
    {
        if (!Directory.Exists(scope))
        {
            return (0, 0);
        }

        long bytes = 0;
        var files = 0;
        foreach (var file in Directory.EnumerateFileSystemEntries(scope))
        {
            ValidateFile(context, file, ref bytes, ref files);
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

}

internal sealed class CapabilityStorageException(string message) : Exception(message);
